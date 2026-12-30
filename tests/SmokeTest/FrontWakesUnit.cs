using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using BannerlordAgents;
using Newtonsoft.Json.Linq;
using TaleWorlds.CampaignSystem;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// What wakes a front I handed to my lieutenant (unit front-wakes, Dec 30): the news between two hours (FrontWakes.Of), when it looks and how many answers it may use (FrontClock), and the
        /// game slowing down for a danger (FrontPace). Written from the entries lieutenant.task-news, .task-danger, .task-host, .task-when, .task-gathers-news, .task-quiet, .task-every-hour,
        /// .task-answers-an-hour, .task-kept-for-danger, .task-used-up, .task-waits, .task-slows, .task-slows-on and section 2 of the contract handed-over. Where they leave something open, a check
        /// takes every reading of it, and a line "note" says how the code reads it. Notes aren't counted. What I settled on Dec 30: only a fight the enemy began (Attacked), a limit that is reached by a lord in a camp, an army or a fight, and a held
        /// place that is besieged are danger; what lasts is told once, a danger or a host again when it was over in between or has grown to twice what it was when last told (lieutenant.task-told-again, .task-grown); food runs
        /// out at 2 days for a lord, at 3 for a besieged place of ours (.task-food-lord, .task-food-place); an hour is the last sixty minutes, and an answer that failed counts; nothing is due while an answer is
        /// awaited, and the clock asks again only after Failed; what was last told lasts over a save and a load (FrontReading); while a danger waits another speed than the one before counts as my word, but going on
        /// after a pause at the speed the danger had set doesn't.
        /// </summary>
        private static void FrontWakesUnitTests(string root) => new FrontWakesUnit().Run();

        /// <summary>
        /// "SmokeTest --front-wakes [words]": these checks alone, in seconds; with words, only the parts whose name holds one of them ("danger", "other news", "lost", "answers", "clock", "chance",
        /// "between", "limit", "orders", "pace", ...; each part's name and time is printed after it).
        /// </summary>
        private static int FrontWakesUnitAlone(string[] args)
        {
            string root = Path.Combine(Path.GetTempPath(), "BannerlordAgents-smoketest-front-wakes");
            try { Directory.Delete(root, true); } catch { /* first run */ }
            Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", root);
            return FrontWakesUnitAloneRun(root, args.Skip(1).ToArray());   // a separate method, so nothing of the module is touched before the folder is set
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int FrontWakesUnitAloneRun(string root, string[] only)
        {
            Check(Paths.Root == root, "the test writes to its own folder, never the game's (" + Paths.Root + ")");
            new FrontWakesUnit { Only = only }.Run();
            Console.WriteLine(_failures == 0 ? "\nALL OF THESE CHECKS PASSED" : "\n" + _failures + " CHECK(S) FAILED");
            return _failures == 0 ? 0 : 1;
        }

        private sealed class FrontWakesUnit
        {
            // the entries' settings: gathers-news, quiet, answers-an-hour, kept-for-danger, waits, pulls-back, grown
            private const double Gathers = 6, Quiet = 24, PullBack = 0.75, Grown = 2;
            private const int Most = 30, Kept = 10, Waits = 180;
            /// <summary>The hour of the game and of real time at which most checks begin. A whole hour, so that an hour counted by the clock on the wall and one counted from the first look are the same.</summary>
            private const double H = 5000;
            private static readonly DateTime R = new DateTime(2026, 12, 30, 14, 0, 0, DateTimeKind.Utc);

            /// <summary>Only the parts whose name holds one of these words; none: all.</summary>
            public string[] Only = new string[0];
            private int _made;

            public void Run()
            {
                Part("danger at once", DangerAtOnce);
                Part("other news waits", OtherNewsWaits);
                Part("a quiet front", QuietFront);
                Part("no news lost", NoneLost);
                Part("answers of an hour", AnswersOfAnHour);
                Part("answers used up", AnswersUsedUp);
                Part("the clock on the wall jumps", WallClockJumps);
                Part("the game's hours jump", GameHoursJump);
                Part("an answer is overdue", AnswerOverdue);
                Part("what the clock says", WhatTheClockSays);
                Part("the clock's settings", ClockSettings);
                Part("looks by chance", LooksByChance);
                Part("nothing new between two hours", NothingNew);
                Part("fights between two hours", Fights);
                Part("sieges between two hours", Sieges);
                Part("hosts between two hours", Hosts);
                Part("lords and food between two hours", LordsAndFood);
                Part("the limit between two hours", TheLimit);
                Part("told again between two hours", ToldAgain);
                Part("told over a save and a load", ToldOverALoad);
                Part("the settings between two hours", NewsSettings);
                Part("orders between two hours", OrdersOfIt);
                Part("not its own", NotItsOwn);
                Part("a first look between two hours", FirstLook);
                Part("many at once between two hours", ManyAtOnce);
                Part("hours by chance", HoursByChance);
                Part("the whole way by chance", WholeWay);
                Part("the pace of the game", ThePace);
            }

            private void Part(string name, Action a)
            {
                if (Only.Length > 0 && !Only.Any(name.Contains)) return;
                var clock = Stopwatch.StartNew();
                try { a(); }
                catch (Exception e) { Check(false, "contract 2, " + name + ": ended early: " + e); }
                Console.WriteLine("  (" + name + ": " + clock.ElapsedMilliseconds + " ms)");
            }

            private static void Note(string what) => Console.WriteLine("  note: " + what);
            private static string N(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
            private static string Say(string reason) => reason == null ? "nothing" : "\"" + reason + "\"";
            /// <summary>What went wrong, for the end of a check's line: the first few, and how many there are.</summary>
            private static string Found(List<string> bad) => bad.Count == 0 ? "" : " (" + bad.Count + " times not; " + string.Join(" | ", bad.Take(3)) + ")";

            // ---------- the clock ----------

            private FrontNews Piece(double hours, bool danger = false, string kind = null) => new FrontNews
            {
                Hours = hours, Kind = kind ?? (danger ? "limit" : "siege"), Text = (danger ? "danger " : "news ") + "#" + ++_made + "#", Lord = danger ? "lord_" + _made : null, Place = danger ? null : "castle_" + _made, Danger = danger
            };

            /// <summary>The news of a look, as a list; a line of the kind "quiet", which the clock may write itself, isn't among it.</summary>
            private static List<FrontNews> Taken(FrontClock c)
            {
                IEnumerable<FrontNews> got = c.Take();
                return got?.Where(n => n.Kind != "quiet").ToList() ?? new List<FrontNews>();
            }

            private static List<FrontNews> Look(FrontClock c, double hours, DateTime real, bool answered = true)
            {
                List<FrontNews> got = Taken(c);
                c.Looked(hours, real);
                if (answered) c.Answered();
                return got;
            }

            /// <summary>A task whose first look is over and answered.</summary>
            private static FrontClock Running(double hours = H, DateTime? real = null)
            {
                var c = new FrontClock();
                Look(c, hours, real ?? R);
                return c;
            }

            /// <summary>Real time passes. It is asked every half minute, as the game asks in every frame: an hour that goes by isn't a clock that jumps.</summary>
            private static DateTime Pass(FrontClock c, DateTime from, DateTime to)
            {
                for (DateTime t = from.AddSeconds(30); t < to; t = t.AddSeconds(30)) c.Left(t);
                return to;
            }

            private static bool DangerFirst(List<FrontNews> got) => !got.SkipWhile(n => n.Danger).Any(n => n.Danger);
            private static readonly Regex Mark = new Regex(@"#\d+#", RegexOptions.CultureInvariant);
            /// <summary>The marks of the pieces in these lines, each as often as it stands there: how a line is worded, and whether two pieces are drawn together in one, is free.</summary>
            private static List<string> Marks(IEnumerable<FrontNews> got) => got.SelectMany(n => Mark.Matches(n.Text ?? "").Cast<Match>().Select(m => m.Value)).ToList();
            private static string Texts(IEnumerable<FrontNews> got) => "[" + string.Join(", ", got.Select(n => n.Text).Take(8)) + (got.Count() > 8 ? ", ... " + got.Count() + " in all" : "") + "]";

            /// <summary>The same pieces, each as often, with the danger first; what is wrong with them, or null.</summary>
            private static string Wrong(List<FrontNews> got, IEnumerable<FrontNews> want)
            {
                List<string> g = Marks(got).OrderBy(x => x, StringComparer.Ordinal).ToList(), w = Marks(want).OrderBy(x => x, StringComparer.Ordinal).ToList();
                if (!g.SequenceEqual(w))
                {
                    List<string> missing = w.Except(g).ToList(), more = g.Except(w).ToList(), twice = g.GroupBy(x => x).Where(x => x.Count() > 1).Select(x => x.Key).ToList();
                    return "missing " + missing.Count + " [" + string.Join(", ", missing.Take(4)) + "], not expected " + more.Count + " [" + string.Join(", ", more.Take(4)) + "], more than once " + twice.Count + " [" + string.Join(", ", twice.Take(4)) + "]";
                }
                return DangerFirst(got) ? null : "a danger stands behind other news: " + Texts(got);
            }
            private static string And(string wrong) => wrong == null ? "" : "; " + wrong;

            private void DangerAtOnce()
            {
                FrontClock c = Running();
                Check(c.Due(H, R) == null, "lieutenant.task-when: right after a look, with no news, there is nothing to look for; found " + Say(c.Due(H, R)));
                FrontNews d1 = Piece(H, true);
                c.Add(d1);
                string why = c.Due(H, R);
                Check(!string.IsNullOrWhiteSpace(why), "lieutenant.task-when: a danger in the very moment after a look wakes the task at once, with a reason; found " + Say(why));
                Check(c.Due(H, R) != null && c.Due(H, R.AddSeconds(1)) != null, "contract 2: asking whether it is due uses nothing up: asked three times before the look, it is still due");
                string wrong = Wrong(Look(c, H, R.AddSeconds(1)), new[] { d1 });
                Check(wrong == null, "lieutenant.task-when: that look has the danger" + And(wrong));
                why = c.Due(H, R.AddSeconds(1)) ?? c.Due(H + 1, R.AddMinutes(1));
                Check(why == null, "lieutenant.task-when: a danger that was looked at and answered isn't due again, neither then nor an hour later; found " + Say(why));

                var bad = new List<string>();
                double hours = H + 1;
                DateTime real = R.AddMinutes(1);
                for (int i = 0; i < 8; i++)
                {
                    hours += 0.0625;
                    real = real.AddSeconds(4);
                    FrontNews d = Piece(hours, true);
                    c.Add(d);
                    if (c.Due(hours, real) == null) bad.Add("danger " + (i + 2) + " at hour +" + N(hours - H) + ": not due");
                    wrong = Wrong(Look(c, hours, real), new[] { d });
                    if (wrong != null) bad.Add("danger " + (i + 2) + ": " + wrong);
                }
                Check(bad.Count == 0, "lieutenant.task-when: eight more dangers, each four minutes of the game after the last, wake it at once each" + Found(bad));

                // danger while other news waits
                c = Running();
                FrontNews a = Piece(H + 1), b = Piece(H + 2);
                c.Add(a);
                c.Add(b);
                Check(c.Due(H + 2, R.AddMinutes(2)) == null, "lieutenant.task-when: two pieces of other news two hours after the look wait; found " + Say(c.Due(H + 2, R.AddMinutes(2))));
                FrontNews dd = Piece(H + 2, true);
                c.Add(dd);
                Check(c.Due(H + 2, R.AddMinutes(2)) != null, "lieutenant.task-when: a danger that comes while other news waits wakes the task at once");
                wrong = Wrong(Look(c, H + 2, R.AddMinutes(2)), new[] { dd, a, b });
                Check(wrong == null, "lieutenant.task-when: the look for a danger brings the news that waited along, the danger first" + And(wrong));
                c.Add(Piece(H + 3));
                why = c.Due(H + Gathers + 1.75, R.AddMinutes(8));
                Check(why == null, "lieutenant.task-gathers-news: other news after a look for a danger waits from that look on, not from the one before: nothing at " + N(Gathers - 0.25) + " hours after it; found " + Say(why));
                Check(c.Due(H + 2 + Gathers, R.AddMinutes(9)) != null, "lieutenant.task-gathers-news: and it comes when " + Gathers + " hours have passed since the look for the danger");

                c = new FrontClock();
                c.Add(Piece(H, true));
                Check(c.Due(H, R) != null, "lieutenant.task-when: a danger wakes a task that hasn't had a look yet, too");
                c = new FrontClock();
                c.Add(Piece(H));
                Note("lieutenant.task-gathers-news: other news before the first look of all is due at once: " + (c.Due(H, R) != null ? "yes" : "no"));

                // danger is what the news says, whatever its kind
                bad.Clear();
                foreach (string kind in new[] { "battle", "siege", "limit", "lord", "place", "host", "food", "order", "decision" })
                {
                    c = Running();
                    c.Add(Piece(H + 1, true, kind));
                    if (c.Due(H + 1, R.AddMinutes(1)) == null) bad.Add(kind);
                }
                Check(bad.Count == 0, "contract 2: a piece of news marked as danger wakes at once, whatever its kind" + Found(bad));
            }

            private void OtherNewsWaits()
            {
                var bad = new List<string>();
                foreach (string kind in new[] { "battle", "siege", "place", "host", "lord", "food", "order", "decision" })
                    foreach (double at in new[] { 0, 0.5, 3, 5.75 })
                    {
                        FrontClock c = Running();
                        FrontNews n = Piece(H + at, false, kind);
                        c.Add(n);
                        foreach (double h in new[] { at, (at + Gathers) / 2, Gathers - 0.01 })
                            if (c.Due(H + h, R.AddMinutes(1)) != null) bad.Add(kind + " of hour " + N(at) + " is due at " + N(h));
                        if (c.Due(H + Gathers, R.AddMinutes(1)) == null) bad.Add(kind + " of hour " + N(at) + " isn't due at exactly " + N(Gathers));
                        if (c.Due(H + Gathers + 0.01, R.AddMinutes(1)) == null) bad.Add(kind + " of hour " + N(at) + " isn't due at " + N(Gathers + 0.01));
                        string wrong = Wrong(Look(c, H + Gathers + 0.01, R.AddMinutes(1)), new[] { n });
                        if (wrong != null) bad.Add(kind + " of hour " + N(at) + ": " + wrong);
                    }
                Check(bad.Count == 0, "lieutenant.task-gathers-news: news of every kind that is no danger waits until " + Gathers + " hours have passed since the last look, whenever it came: not just before, but exactly then and just after" + Found(bad));

                FrontClock k = Running();
                List<FrontNews> many = Enumerable.Range(0, 20).Select(i => Piece(H + i * 0.25)).ToList();
                int early = 0;
                foreach (FrontNews n in many)
                {
                    k.Add(n);
                    if (k.Due(n.Hours, R.AddSeconds(30)) != null) early++;
                }
                string w = Wrong(Look(k, H + Gathers, R.AddMinutes(2)), many);
                Check(early == 0 && w == null, "lieutenant.task-gathers-news: twenty pieces that come one after the other in five hours wake nobody and come together in one look" + (early > 0 ? "; due " + early + " times before" : "") + And(w));
                Check(k.Due(H + Gathers, R.AddMinutes(2)) == null, "lieutenant.task-when: after that look nothing is due any more");

                k = Running();
                Check(k.Due(H + 10, R.AddMinutes(3)) == null, "lieutenant.task-when: ten hours without news: nothing to look for yet; found " + Say(k.Due(H + 10, R.AddMinutes(3))));
                k.Add(Piece(H + 10));
                Check(k.Due(H + 10, R.AddMinutes(3)) != null, "lieutenant.task-gathers-news: news that comes ten hours after the last look has nothing left to wait for");

                k = Running();
                k.Add(Piece(H - 40));   // an hour of its own from long before the look
                k.Add(Piece(H + 40));   // and one from after it
                Check(k.Due(H + 2, R.AddMinutes(3)) == null && k.Due(H + Gathers, R.AddMinutes(3)) != null, "lieutenant.task-gathers-news: it is the last look that counts, not the hour the news itself carries");

                // look after look: never sooner than the set time, never later
                k = Running();
                bad.Clear();
                double last = H, looks = 0;
                DateTime real = R;
                for (int q = 1; q <= 600; q++)
                {
                    double h = H + q * 0.25;
                    real = real.AddSeconds(40);
                    k.Add(Piece(h));
                    if (k.Due(h, real) == null) { if (h - last >= Gathers) bad.Add("nothing at " + N(h - last) + " hours"); continue; }
                    if (h - last < Gathers) bad.Add("a look after " + N(h - last) + " hours");
                    Look(k, h, real);
                    last = h;
                    looks++;
                }
                Check(bad.Count == 0 && looks == 25, "lieutenant.task-gathers-news: news in every quarter of 150 hours makes a look every " + Gathers + " hours, 25 in all; found " + looks + Found(bad));

                // I am away: the game stands, the real hours pass
                k = Running();
                k.Add(Piece(H + 1));
                Pass(k, R, R.AddHours(9));
                Check(k.Due(H + 1, R.AddHours(9)) == null, "lieutenant.task-gathers-news: these are hours of the game: while it stands for nine real hours, other news goes on waiting; found " + Say(k.Due(H + 1, R.AddHours(9))));
                k = Running();
                Pass(k, R, R.AddHours(30));
                Check(k.Due(H + 1, R.AddHours(30)) == null, "lieutenant.task-quiet: and a quiet front isn't looked at because thirty real hours have passed; found " + Say(k.Due(H + 1, R.AddHours(30))));
            }

            private void QuietFront()
            {
                FrontClock c = Running();
                Check(c.Due(H + Quiet - 0.01, R.AddMinutes(1)) == null, "lieutenant.task-quiet: just before " + Quiet + " hours without news it doesn't look by itself; found " + Say(c.Due(H + Quiet - 0.01, R.AddMinutes(1))));
                string why = c.Due(H + Quiet, R.AddMinutes(1));
                Check(!string.IsNullOrWhiteSpace(why) && c.Due(H + Quiet, R.AddMinutes(1)) != null, "lieutenant.task-quiet: at exactly " + Quiet + " hours it looks by itself, as long as nobody has looked; found " + Say(why));
                List<FrontNews> all = ((IEnumerable<FrontNews>)c.Take())?.ToList() ?? new List<FrontNews>();
                Check(all.All(n => n.Kind == "quiet" && !n.Danger), "lieutenant.task-quiet: a look by itself has no news, or only a line that says it is quiet; found " + Texts(all));
                Note("lieutenant.task-quiet: Due says " + Say(why) + ", Take gives " + (all.Count == 0 ? "nothing" : all.Count + " of the kind quiet"));
                c.Looked(H + Quiet, R.AddMinutes(1));
                c.Answered();
                why = c.Due(H + Quiet, R.AddMinutes(1)) ?? c.Due(H + Quiet + 5, R.AddMinutes(1)) ?? c.Due(H + 2 * Quiet - 0.01, R.AddMinutes(2));
                Check(why == null, "lieutenant.task-when: that is one look, not one an hour from then on; found " + Say(why));
                Check(c.Due(H + 2 * Quiet, R.AddMinutes(2)) != null, "lieutenant.task-quiet: after another " + Quiet + " hours without a look it looks again");
                c = Running();
                Check(c.Due(H + Quiet + 0.01, R.AddMinutes(1)) != null, "lieutenant.task-quiet: it looks by itself just after " + Quiet + " hours, too");

                c = Running();
                c.Add(Piece(H + 20, true));
                Look(c, H + 20, R.AddMinutes(1));
                Check(c.Due(H + Quiet + 1, R.AddMinutes(2)) == null && c.Due(H + 20 + Quiet, R.AddMinutes(2)) != null, "lieutenant.task-quiet: the time counts from the last look, whatever that was for");

                c = Running();
                double h = H;
                int looks = 0;
                DateTime real = R;
                for (int i = 0; i < 240; i++)
                {
                    h += 1;
                    real = real.AddSeconds(20);
                    if (c.Due(h, real) == null) continue;
                    looks++;
                    Look(c, h, real);
                }
                Check(looks == 10, "lieutenant.task-quiet: ten quiet days make ten looks; found " + looks);
            }

            private void NoneLost()
            {
                // what comes while an answer is awaited
                FrontClock c = Running();
                FrontNews first = Piece(H + 1, true);
                c.Add(first);
                Look(c, H + 1, R.AddMinutes(1), false);
                FrontNews other = Piece(H + 1.5), danger = Piece(H + 2, true), third = Piece(H + 2);
                c.Add(other);
                c.Add(danger);
                string meanwhile = c.Due(H + 2, R.AddMinutes(1).AddSeconds(20));
                c.Add(third);
                Check(meanwhile == null, "lieutenant.task-when: a danger that comes while an answer is awaited isn't due before that answer; found " + Say(meanwhile));
                c.Answered();
                Check(c.Due(H + 2, R.AddMinutes(1).AddSeconds(40)) != null, "lieutenant.task-when: and wakes the task as soon as it is there");
                string wrong = Wrong(Look(c, H + 2, R.AddMinutes(1).AddSeconds(40)), new[] { danger, other, third });
                Check(wrong == null, "lieutenant.news-none-lost: what came while an answer was awaited stands in the next look, and what was answered doesn't" + And(wrong));

                c = Running();
                other = Piece(H + 1);
                c.Add(other);
                c.Answered();   // an answer to words of mine, or a late one
                wrong = Wrong(Look(c, H + Gathers, R.AddMinutes(1)), new[] { other });
                Check(wrong == null, "lieutenant.news-none-lost: an answer uses up only news it was shown: what nobody has looked at yet still waits" + And(wrong));

                // between taking the news and noting the look
                c = Running();
                c.Add(Piece(H + 1, true));
                Taken(c);
                FrontNews between = Piece(H + 1);
                c.Add(between);
                c.Looked(H + 1, R.AddMinutes(1));
                c.Answered();
                wrong = Wrong(Look(c, H + 1 + Gathers, R.AddMinutes(2)), new[] { between });
                Check(wrong == null, "lieutenant.news-none-lost: news that comes between taking the news of a look and noting that look stands in the next one" + And(wrong));

                // each piece once
                c = Running();
                c.Add(Piece(H, true));
                Look(c, H, R);
                List<FrontNews> again = Taken(c);
                Check(again.Count == 0, "contract 2: what was taken and answered isn't taken a second time; found " + Texts(again));

                // after a failure
                c = Running();
                FrontNews old1 = Piece(H + 1, true), old2 = Piece(H + 1, false, "order");
                c.Add(old2);
                c.Add(old1);
                Look(c, H + 1, R.AddMinutes(1), false);
                c.Failed(R.AddMinutes(1).AddSeconds(90));
                string after = c.Due(H + 1, R.AddMinutes(1).AddSeconds(91));
                Check(after != null, "lieutenant.task-waits: after an answer that failed the task is asked once more, at once; found " + Say(after));
                FrontNews new1 = Piece(H + 2, true), new2 = Piece(H + 2);
                c.Add(new2);
                c.Add(new1);
                Check(c.Due(H + 2, R.AddMinutes(3)) != null, "lieutenant.task-when: a new danger after an answer that failed wakes the task at once");
                List<FrontNews> got = Look(c, H + 2, R.AddMinutes(3));
                List<string> marks = Marks(got);
                Check(Marks(new[] { new1, new2 }).All(m => marks.Count(x => x == m) == 1) && marks.Distinct().Count() == marks.Count && DangerFirst(got), "lieutenant.news-none-lost: what came after an answer that failed stands in the next look, once, the danger first; found "
                      + Texts(got));
                wrong = Wrong(got, new[] { old1, old2, new1, new2 });
                Check(wrong == null, "lieutenant.news-none-lost: a message brings all that came since the last one it answered: the news of a look whose answer failed comes again with the next" + And(wrong));
                again = Look(c, H + 2 + Gathers, R.AddMinutes(4));
                Check(again.Count == 0, "contract 2: once that one is answered, none of it comes a third time; found " + Texts(again));

                // once more, not again and again
                var bad = new List<string>();
                foreach (string what in new[] { "a danger", "other news", "a quiet day" })
                {
                    c = Running();
                    double h = H + (what == "a danger" ? 1 : what == "other news" ? Gathers : Quiet);
                    if (what != "a quiet day") c.Add(Piece(h, what == "a danger"));
                    if (c.Due(h, R.AddMinutes(1)) == null) bad.Add(what + ": not due at first");
                    List<FrontNews> one = Look(c, h, R.AddMinutes(1), false);
                    c.Failed(R.AddMinutes(2.5));
                    if (c.Due(h, R.AddMinutes(2.6)) == null) bad.Add(what + ": not asked once more");
                    List<FrontNews> two = Look(c, h, R.AddMinutes(2.6), false);
                    if (!Marks(one).SequenceEqual(Marks(two))) bad.Add(what + ": first " + Texts(one) + ", then " + Texts(two));
                    c.Failed(R.AddMinutes(4.1));
                    string thrice = c.Due(h, R.AddMinutes(4.2)) ?? c.Due(h + 0.5, R.AddMinutes(9));
                    if (thrice != null) bad.Add(what + ": asked a third time, " + Say(thrice));
                    c.Add(Piece(h + 0.5, true));
                    if (c.Due(h + 0.5, R.AddMinutes(9)) == null) bad.Add(what + ": the next danger isn't due");
                }
                Check(bad.Count == 0, "lieutenant.task-no-answer: a look whose answer failed is asked once more with the same news, whatever it was for; if that fails too, not a third time, only with its next news" + Found(bad));

                // no second asking before its time
                c = Running();
                c.Add(Piece(H + 1, true));
                Look(c, H + 1, R.AddMinutes(1), false);
                string early = c.Due(H + 1, R.AddMinutes(1)) ?? c.Due(H + 2, R.AddMinutes(1).AddSeconds(30)) ?? c.Due(H + 3, R.AddMinutes(1).AddSeconds(Waits - 1));
                early = early ?? c.Due(H + 3, R.AddMinutes(1).AddSeconds(Waits + 1)) ?? c.Due(H + 4, R.AddMinutes(12));
                Check(early == null, "lieutenant.task-waits: while an answer is awaited nothing is asked a second time, neither before the " + Waits + " seconds nor after them: the clock asks again only after Failed; found " + Say(early));

                // several in a row
                c = Running();
                var sent = new List<FrontNews> { Piece(H + 1, true) };
                c.Add(sent[0]);
                bad.Clear();
                for (int i = 1; i <= 4; i++)
                {
                    got = Look(c, H + i, R.AddMinutes(3 * i), false);
                    marks = Marks(got);
                    if (marks.Distinct().Count() < marks.Count) bad.Add("look " + i + " has a piece twice: " + Texts(got));
                    if (!marks.Contains(Marks(new[] { sent.Last() })[0])) bad.Add("look " + i + " lacks the newest news");
                    c.Failed(R.AddMinutes(3 * i).AddSeconds(90));
                    sent.Add(Piece(H + i + 0.5));
                    c.Add(sent.Last());
                    sent.Add(Piece(H + i + 0.5, true));
                    c.Add(sent.Last());
                }
                wrong = Wrong(Look(c, H + 5, R.AddMinutes(16)), sent);
                Check(bad.Count == 0 && wrong == null, "lieutenant.news-none-lost: after four answers in a row that failed the fifth look has all the news since the last answer, each piece once" + And(wrong) + Found(bad));

                // very many, and out of order
                c = Running();
                var rnd = new Random(20261230);
                List<FrontNews> many = Enumerable.Range(0, 5000).Select(i => Piece(H + rnd.Next(0, 600) / 100.0, rnd.Next(10) == 0)).ToList();
                var clock = Stopwatch.StartNew();
                foreach (FrontNews n in many)
                {
                    c.Add(n);
                    c.Due(H + 5, R.AddMinutes(1));
                }
                got = Look(c, H + 6, R.AddMinutes(1));
                clock.Stop();
                wrong = Wrong(got, many);
                Check(wrong == null, "lieutenant.news-none-lost: of 5,000 pieces whose hours come in no order every one is in the look, once, all dangers first" + And(wrong));
                Check(clock.ElapsedMilliseconds < 5000, "contract 2: 5,000 pieces, each followed by the question whether it is due, take " + clock.ElapsedMilliseconds + " ms (less than 5,000)");
                c = Running();
                many = Enumerable.Range(0, 30).Select(i => Piece(H + 5 - i * 0.125, i == 3 || i == 29)).ToList();
                foreach (FrontNews n in many) c.Add(n);
                wrong = Wrong(Look(c, H + 6, R.AddMinutes(1)), many);
                Check(wrong == null, "lieutenant.news-none-lost: pieces that come with their hours running backwards are all there, the two dangers first" + And(wrong));

                // the piece itself
                c = Running();
                var exact = new FrontNews { Hours = H + 1.25, Kind = "lord", Text = "Halbarad was taken prisoner by Grakmaw.", Lord = "lord_halbarad", Place = "castle_tharbad", Danger = false };
                c.Add(exact);
                FrontNews back = Look(c, H + 6, R.AddMinutes(1)).FirstOrDefault();
                Check(back != null && back.Hours == H + 1.25 && back.Kind == "lord" && (back.Text ?? "").Contains("Halbarad was taken prisoner by Grakmaw") && back.Lord == "lord_halbarad" && back.Place == "castle_tharbad" && !back.Danger, "contract 2: a piece comes out as it went in, with its hour, kind, text, lord and place");
            }

            /// <summary>So many looks one after the other, half a minute of real time apart, each with a piece of news of its own.</summary>
            private void Use(FrontClock c, ref double hours, ref DateTime real, int looks, bool danger, List<string> bad)
            {
                for (int i = 0; i < looks; i++)
                {
                    hours += danger ? 0.5 : Gathers;
                    real = real.AddSeconds(30);
                    FrontNews n = Piece(hours, danger);
                    c.Add(n);
                    if (c.Due(hours, real) == null) bad.Add((danger ? "danger" : "news") + " " + (i + 1) + " with " + c.Left(real) + " answers left: not due");
                    string wrong = Wrong(Look(c, hours, real), new[] { n });
                    if (wrong != null) bad.Add((danger ? "danger" : "news") + " " + (i + 1) + ": " + wrong);
                }
            }

            private void AnswersOfAnHour()
            {
                var c = new FrontClock();
                Check(c.Left(R) == Most, "lieutenant.task-answers-an-hour: a task that hasn't looked yet has " + Most + " answers; found " + c.Left(R));
                var bad = new List<string>();
                double h = H;
                DateTime real = R;
                for (int i = 1; i <= Most; i++)
                {
                    real = real.AddSeconds(20);
                    h += 0.25;
                    c.Add(Piece(h, true));
                    if (c.Due(h, real) == null) bad.Add("danger " + i + ": not due");
                    Look(c, h, real);
                    if (c.Left(real) != Most - i) bad.Add("after " + i + " looks " + c.Left(real) + " are left");
                    if (i < Most && c.UsedUp(real)) bad.Add("used up after " + i);
                }
                Check(bad.Count == 0, "lieutenant.task-answers-an-hour: each look uses one answer; dangers get all " + Most + " of an hour, and none is used up before the last" + Found(bad));

                // ordinary news stops at the ten that are kept
                c = Running();
                bad.Clear();
                h = H;
                real = R;
                Use(c, ref h, ref real, Most - Kept - 1, false, bad);
                Check(bad.Count == 0 && c.Left(real) == Kept, "lieutenant.task-kept-for-danger: other news gets " + (Most - Kept) + " answers in an hour, the twentieth among them; found " + c.Left(real) + " left" + Found(bad));
                FrontNews waits = Piece(h + 1);
                c.Add(waits);
                string due = c.Due(h + Gathers + 1, real.AddSeconds(30));
                Check(due == null, "lieutenant.task-used-up: with " + Kept + " left, other news doesn't wake the task any more, however long it waited; found " + Say(due));
                h += Quiet + 5;
                real = real.AddSeconds(60);
                due = c.Due(h, real);
                Check(due == null, "lieutenant.task-used-up: nor does a day without a look: only danger does; found " + Say(due));
                Check(!c.UsedUp(real), "lieutenant.task-used-up: with those for danger left, I am told nothing yet");
                FrontNews d = Piece(h, true);
                c.Add(d);
                Check(c.Due(h, real) != null, "lieutenant.task-kept-for-danger: the twenty-first answer is there for a danger");
                string wrong = Wrong(Look(c, h, real), new[] { d, waits });
                Check(wrong == null, "lieutenant.news-none-lost: and the news that had to wait comes with it" + And(wrong));
                bad.Clear();
                Use(c, ref h, ref real, Kept - 1, true, bad);
                Check(bad.Count == 0 && c.Left(real) == 0, "lieutenant.task-kept-for-danger: dangers get the other nine, the thirtieth among them; found " + c.Left(real) + " left" + Found(bad));
                c.Add(Piece(h, true));
                due = c.Due(h, real.AddSeconds(5));
                Check(due == null, "lieutenant.task-answers-an-hour: a thirty-first answer in the hour there is none, not for a danger either; found " + Say(due));

                // looks nothing woke it for: words of mine go to the task at once
                c = new FrontClock();
                for (int i = 0; i < Most + 6; i++) Look(c, H + i, R.AddSeconds(i));
                int left = c.Left(R.AddMinutes(1));
                Check(left == 0, "contract 2: more looks than there are answers (for words of mine) leave none, not less than none; found " + left);

                // an hour later there are answers again
                c = Running();
                h = H;
                real = R;
                bad.Clear();
                Use(c, ref h, ref real, Most - 1, true, bad);
                Pass(c, real, R.AddMinutes(60).AddSeconds(-1));
                left = c.Left(R.AddMinutes(60).AddSeconds(-1));
                Check(left == 0, "lieutenant.task-answers-an-hour: thirty looks from 14:00:00 to 14:14:30: at 14:59:59 none is left; found " + left);
                left = c.Left(R.AddMinutes(60).AddSeconds(1));
                Check(left == 1, "lieutenant.task-answers-an-hour: an hour is the last sixty minutes: at 15:00:01 only the first look is over, so one is left; found " + left);
                Pass(c, R.AddMinutes(60).AddSeconds(1), R.AddMinutes(67).AddSeconds(10));
                left = c.Left(R.AddMinutes(67).AddSeconds(10));
                Check(left == 15, "lieutenant.task-answers-an-hour: at 15:07:10 fifteen are; found " + left);
                Pass(c, R.AddMinutes(67).AddSeconds(10), R.AddMinutes(75));
                left = c.Left(R.AddMinutes(75));
                Check(left == Most, "lieutenant.task-answers-an-hour: and all at 15:15; found " + left);

                // a failed answer counts as well
                c = new FrontClock();
                c.Add(Piece(H, true));
                Look(c, H, R, false);
                c.Failed(R.AddSeconds(90));
                left = c.Left(R.AddSeconds(91));
                Look(c, H, R.AddSeconds(92), false);
                c.Failed(R.AddSeconds(182));
                int then = c.Left(R.AddSeconds(183));
                Check(left == Most - 1 && then == Most - 2, "lieutenant.task-answers-an-hour: an answer that failed counts among the thirty, and so does the second one; found " + left + ", then " + then);

                // the last answer fails: nothing is left to ask once more with
                c = new FrontClock();
                h = H;
                real = R;
                bad.Clear();
                Use(c, ref h, ref real, Most - 1, true, bad);
                FrontNews end = Piece(h, true);
                c.Add(end);
                Look(c, h, real.AddSeconds(5), false);
                c.Failed(real.AddSeconds(95));
                due = c.Due(h, real.AddSeconds(96));
                Pass(c, real.AddSeconds(96), R.AddMinutes(80));
                string later = c.Due(h, R.AddMinutes(80));
                wrong = Wrong(Look(c, h, R.AddMinutes(80)), new[] { end });
                Check(due == null && later != null && wrong == null, "lieutenant.task-used-up: the thirtieth answer fails: it isn't asked once more in that hour, but as soon as there is an answer again, with the same news; found " + Say(due) + ", then " + Say(later) + And(wrong));
            }

            private void AnswersUsedUp()
            {
                FrontClock c = Running();
                double h = H;
                DateTime real = R;
                var bad = new List<string>();
                Check(!c.UsedUp(R), "lieutenant.task-used-up: a new task has answers, so I am told nothing");
                var waiting = new List<FrontNews>();
                for (int round = 1; round <= 3; round++)
                {
                    Use(c, ref h, ref real, Most - Kept - (round == 1 ? 1 : 0), false, bad);
                    bool early = c.UsedUp(real);
                    Use(c, ref h, ref real, Kept, true, bad);
                    int told = 0;
                    for (int i = 0; i < 40; i++)
                    {
                        real = real.AddSeconds(1);
                        h += 1;
                        if (c.UsedUp(real)) told++;
                        if (i % 10 != 5) continue;
                        FrontNews n = Piece(h, i > 20);   // news goes on coming
                        waiting.Add(n);
                        c.Add(n);
                        if (c.Due(h, real) != null) bad.Add("time " + round + ": due with nothing left");
                    }
                    Check(bad.Count == 0 && !early && told == 1, "lieutenant.task-used-up: time " + round + " that all answers are used up: I am told once, not before and not in every moment after; told " + told + " times" + (early ? ", and once while ten were left" : "") + Found(bad));
                    real = Pass(c, real, real.AddHours(2.5));
                    Check(!c.UsedUp(real) && c.Left(real) == Most, "lieutenant.task-used-up: when the hour is over there are answers again, and nothing is told; found " + c.Left(real));
                    Check(c.Due(h, real) != null, "lieutenant.task-used-up: a danger that had to wait for answers wakes the task when there are answers again");
                    string wrong = Wrong(Look(c, h, real), waiting);
                    Check(wrong == null, "lieutenant.news-none-lost: what came while the answers were used up is all in that look, the dangers first" + And(wrong));
                    waiting.Clear();
                    real = Pass(c, real, real.AddHours(2.5));
                }

                // other news alone, held back by the ten that are kept
                c = Running();
                h = H;
                real = R;
                bad.Clear();
                Use(c, ref h, ref real, Most - Kept - 1, false, bad);
                FrontNews[] held = { Piece(h + 1), Piece(h + 2) };
                foreach (FrontNews n in held) c.Add(n);
                h += Gathers + 2;
                bool none = c.Due(h, real.AddMinutes(1)) == null;
                real = Pass(c, real, real.AddHours(2.5));
                bool then = c.Due(h, real) != null;
                string w = Wrong(Look(c, h, real), held);
                Check(none && then && w == null, "lieutenant.task-used-up: other news held back at the ten that are kept comes when the hour is over" + (none ? "" : "; it was due before") + (then ? "" : "; it isn't due then") + And(w));
            }

            private void WallClockJumps()
            {
                // the clock is set back a day while answers are used up
                var c = new FrontClock();
                double h = H;
                DateTime real = R;
                var bad = new List<string>();
                Use(c, ref h, ref real, Most, true, bad);
                c.UsedUp(real);
                FrontNews d = Piece(h, true);
                c.Add(d);
                DateTime back = real.AddDays(-1);
                int left = c.Left(back);
                Check(left == Most, "contract 2: the real clock goes back a day while all answers are used up: they are counted anew from there; found " + left);
                Check(c.Due(h, back) != null, "lieutenant.task-used-up: and the danger that waited wakes the task at once");
                string wrong = Wrong(Look(c, h, back), new[] { d });
                Check(wrong == null, "lieutenant.news-none-lost: the news of before the jump is still there" + And(wrong));
                left = c.Left(back.AddMinutes(1));
                Check(left == Most - 1, "lieutenant.task-answers-an-hour: and looks count as before; found " + left + " left after one");

                // an hour back, as in October, with some answers used
                foreach (int used in new[] { 5, 20, 30 })
                {
                    c = new FrontClock();
                    h = H;
                    real = R;
                    bad.Clear();
                    Use(c, ref h, ref real, used, true, bad);
                    back = real.AddHours(-1);
                    left = c.Left(back);
                    Check(bad.Count == 0 && left == Most, "contract 2: the real clock goes back an hour after " + used + " looks: the answers are counted anew from there; found " + left + Found(bad));
                    DateTime on = back;
                    Use(c, ref h, ref on, Most, true, bad);
                    c.Add(Piece(h, true));
                    string due = c.Due(h, on.AddSeconds(5));
                    left = c.Left(on.AddSeconds(5));
                    Check(bad.Count == 0 && left == 0 && due == null, "contract 2: from there it gets thirty, and not one more in that hour; found " + left + " left, then " + Say(due) + Found(bad));
                    Pass(c, on.AddSeconds(5), on.AddMinutes(60).AddSeconds(1));
                    left = c.Left(on.AddMinutes(60).AddSeconds(1));
                    Check(left == Most, "lieutenant.task-answers-an-hour: and an hour after the last of them all are there again; found " + left);
                }

                // half a minute: a clock that is put right
                foreach (int seconds in new[] { 5, 30, 50 })
                {
                    c = Running();
                    h = H;
                    real = R;
                    bad.Clear();
                    Use(c, ref h, ref real, Most - Kept - 1, false, bad);
                    FrontNews waits = Piece(h + 1);
                    c.Add(waits);
                    DateTime less = real.AddSeconds(-seconds);
                    left = c.Left(less);
                    string due = c.Due(h + Gathers, less);
                    Check(bad.Count == 0 && left == Kept && due == null, "contract 2: the real clock goes back " + seconds + " seconds: nothing changes, ten are left and other news still has to wait; found " + left + ", due " + Say(due) + Found(bad));
                    c = new FrontClock();
                    h = H;
                    real = R;
                    Use(c, ref h, ref real, Most, true, bad);
                    bool first = c.UsedUp(real), again = c.UsedUp(real.AddSeconds(-seconds)) || c.UsedUp(real);
                    left = c.Left(real);
                    Check(first && !again && left == 0, "contract 2: nor, with all of them used up, does that give new ones or tell me a second time; found " + left + " left, told first " + first + ", again " + again);
                }
                c = Running();
                h = H;
                real = R;
                Use(c, ref h, ref real, 19, true, bad);
                left = c.Left(real.AddSeconds(-70));
                Check(left == Most, "contract 2: seventy seconds back are more than a minute: counted anew; found " + left);

                c = new FrontClock();
                bad.Clear();
                h = H;
                real = R;
                var looks = new List<DateTime>();
                for (int i = 0; i < 400; i++)
                {
                    if (i % 47 == 33) looks.Clear();
                    real = i % 47 == 33 ? real.AddHours(-1) : i % 9 == 4 ? real.AddSeconds(-20) : real.AddSeconds(30);
                    h += 1;
                    c.Add(Piece(h, true));
                    left = c.Left(real);
                    int want = Most - looks.Count(t => real - t < TimeSpan.FromHours(1));
                    if (left != want) bad.Add("step " + i + ": " + left + " left, not " + want);
                    if ((c.Due(h, real) != null) != (left > 0)) bad.Add("step " + i + ": " + left + " left, due " + Say(c.Due(h, real)));
                    if (left <= 0) continue;
                    Look(c, h, real);
                    looks.Add(real);
                }
                Check(bad.Count == 0, "contract 2: the real clock goes back an hour and is put right by twenty seconds, again and again: the answers are counted anew only after an hour back, and a danger wakes exactly when one is left" + Found(bad));

                // eight real hours
                c = new FrontClock();
                h = H;
                real = R;
                bad.Clear();
                Use(c, ref h, ref real, Most, true, bad);
                c.UsedUp(real);
                real = Pass(c, real, real.AddHours(8));
                Check(c.Left(real) == Most && !c.UsedUp(real), "lieutenant.task-used-up: eight hours later all answers are there and nothing is told; found " + c.Left(real));
                Check(c.Due(h, real) == null, "lieutenant.task-when: and with no news and the game at the same hour nothing is due; found " + Say(c.Due(h, real)));
                c.Add(Piece(h + 1));
                Check(c.Due(h + 1, real) == null && c.Due(h + Gathers, real) != null, "lieutenant.task-gathers-news: other news waits its " + Gathers + " hours of the game as always");

                // hours while an answer was awaited
                c = Running();
                FrontNews before = Piece(H + 1, true), after = Piece(H + 1);
                c.Add(before);
                Look(c, H + 1, R.AddMinutes(1), false);
                c.Add(after);
                Pass(c, R.AddMinutes(1), R.AddHours(9));
                c.Failed(R.AddHours(9));
                FrontNews fresh = Piece(H + 2, true);
                c.Add(fresh);
                Check(c.Due(H + 2, R.AddHours(9).AddMinutes(1)) != null, "lieutenant.task-when: an answer that is given up only after nine hours doesn't stop the next danger");
                List<FrontNews> got = Look(c, H + 2, R.AddHours(9).AddMinutes(1));
                List<string> marks = Marks(got);
                Check(Marks(new[] { fresh, after }).All(m => marks.Count(x => x == m) == 1), "lieutenant.news-none-lost: nor loses what came meanwhile; found " + Texts(got));
            }

            private void GameHoursJump()
            {
                // fast-forward: 45 hours at once
                FrontClock c = Running();
                double h = H + 45;
                Check(c.Due(h, R.AddSeconds(30)) != null, "lieutenant.task-quiet: after a gap of 45 hours without news it looks");
                Look(c, h, R.AddSeconds(30));
                string why = c.Due(h, R.AddSeconds(31)) ?? c.Due(h + 3, R.AddSeconds(32));
                Check(why == null, "lieutenant.task-when: one look for the whole gap, none owed for the first of its two days; found " + Say(why));
                Check(c.Due(h + Quiet - 0.5, R.AddMinutes(1)) == null && c.Due(h + Quiet, R.AddMinutes(1)) != null, "lieutenant.task-quiet: and the next one " + Quiet + " hours after it");
                c = Running();
                List<FrontNews> gap = Enumerable.Range(1, 45).Select(i => Piece(H + i, i == 40)).ToList();
                foreach (FrontNews n in gap) c.Add(n);
                bool due = c.Due(h, R.AddSeconds(30)) != null;
                string wrong = Wrong(Look(c, h, R.AddSeconds(30)), gap);
                Check(due && wrong == null && c.Due(h, R.AddSeconds(31)) == null, "lieutenant.task-every-hour: the news of all 45 hours of a gap is in one look, the danger first, and none is owed after it" + And(wrong));
                var bad = new List<string>();
                c = Running();
                h = H;
                DateTime real = R;
                for (int i = 1; i <= 12; i++)
                {
                    h += 45;
                    real = real.AddSeconds(25);
                    c.Add(Piece(h));
                    if (c.Due(h, real) == null) bad.Add("gap " + i + ": not due");
                    Look(c, h, real);
                    if (c.Due(h, real) != null) bad.Add("gap " + i + ": due twice");
                }
                Check(bad.Count == 0, "lieutenant.task-gathers-news: twelve gaps of 45 hours in five minutes of real time make a look each, and only one" + Found(bad));

                // a load goes back in the game's time
                foreach (double gone in new double[] { 5, 200, 4000 })
                {
                    c = Running();
                    double to = H - gone;
                    real = R.AddMinutes(5);
                    c.Due(to, real);
                    c.Add(Piece(to, true));
                    Check(c.Due(to, real) != null, "lieutenant.task-when: a load goes " + N(gone) + " hours back: a danger wakes the task at once");
                    Look(c, to, real);
                    c.Add(Piece(to + 1));
                    Check(c.Due(to + Gathers - 0.25, real) == null && c.Due(to + Gathers, real) != null, "lieutenant.task-gathers-news: and after that look other news waits its " + Gathers + " hours again");

                    c = Running();
                    FrontNews n1 = Piece(to + 1);
                    double at = double.NaN;
                    for (double x = to; x <= to + 48 && double.IsNaN(at); x += 0.5)
                    {
                        if (x == to + 1) c.Add(n1);
                        if (c.Due(x, real) != null && x >= to + 1) at = x;
                    }
                    Check(at <= to + 1 + Gathers, "lieutenant.task-gathers-news: a load goes " + N(gone) + " hours back: other news of the first hour after it comes within " + Gathers + " hours, and doesn't wait for the hour of the game I left; it came "
                          + (double.IsNaN(at) ? "not within two days" : "after " + N(at - to - 1) + " hours"));
                    c = Running();
                    at = double.NaN;
                    for (double x = to; x <= to + 72 && double.IsNaN(at); x += 0.5) if (c.Due(x, real) != null) at = x;
                    Check(at <= to + Quiet, "lieutenant.task-quiet: and a quiet front is looked at within " + Quiet + " hours after that load; it was " + (double.IsNaN(at) ? "not within three days" : "after " + N(at - to) + " hours"));
                }
            }

            private void AnswerOverdue()
            {
                var c = new FrontClock();
                FrontClock idle = Running();
                Pass(idle, R, R.AddHours(5));
                Check(!c.Overdue(R) && !idle.Overdue(R.AddHours(5)), "lieutenant.task-waits: where no answer is awaited none is overdue, neither before the first look nor hours after one that was answered");
                c = Running();
                c.Add(Piece(H + 1, true));
                Look(c, H + 1, R.AddMinutes(10), false);
                Check(!c.Overdue(R.AddMinutes(10)) && !c.Overdue(R.AddMinutes(10).AddSeconds(Waits - 1)), "lieutenant.task-waits: up to a second before " + Waits + " seconds are over an answer isn't overdue");
                Check(c.Overdue(R.AddMinutes(10).AddSeconds(Waits + 1)) && c.Overdue(R.AddMinutes(20)), "lieutenant.task-waits: after " + Waits + " seconds of real time it is, and stays so until something is done about it");
                c.Failed(R.AddMinutes(20));
                Check(!c.Overdue(R.AddMinutes(20)) && !c.Overdue(R.AddMinutes(30)), "lieutenant.task-waits: once it is given up (Failed) nothing is awaited, so nothing is overdue");
                Look(c, H + 1, R.AddMinutes(31), false);
                Check(!c.Overdue(R.AddMinutes(31).AddSeconds(Waits - 1)) && c.Overdue(R.AddMinutes(31).AddSeconds(Waits + 1)), "lieutenant.task-waits: the second asking has its own " + Waits + " seconds");
                c.Answered();
                Check(!c.Overdue(R.AddMinutes(60)), "lieutenant.task-waits: an answer that came late is there: nothing is overdue any more");
                foreach (int gone in new[] { 1, 3, 24 })
                {
                    c = Running();
                    FrontNews asked = Piece(H + 1, true);
                    c.Add(asked);
                    Look(c, H + 1, R.AddMinutes(10), false);
                    bool before = c.Overdue(R.AddMinutes(10).AddSeconds(100));
                    DateTime back = R.AddMinutes(10).AddSeconds(101).AddHours(-gone);
                    before |= c.Overdue(back) || c.Overdue(back.AddSeconds(Waits - 1));
                    bool over = c.Overdue(back.AddSeconds(Waits + 1));
                    c.Failed(back.AddSeconds(Waits + 2));
                    string again = c.Due(H + 1, back.AddSeconds(Waits + 3)), wrong = Wrong(Look(c, H + 1, back.AddSeconds(Waits + 3)), new[] { asked });
                    Check(!before && over && again == "again" && wrong == null, "lieutenant.task-waits: an answer is out, the real clock goes back " + gone + " hours, no answer comes: the wait begins anew from there, so it is overdue " + Waits
                          + " seconds later and asked once more, not hours later; found overdue too early " + before + ", then " + over + ", due " + Say(again) + And(wrong));
                }
                c = Running();
                Look(c, H + 1, R.AddMinutes(10), false);
                bool early = c.Overdue(R.AddMinutes(10).AddSeconds(100)) || c.Overdue(R.AddMinutes(10).AddSeconds(70)) || c.Overdue(R.AddMinutes(10).AddSeconds(Waits - 1));
                Check(!early && c.Overdue(R.AddMinutes(10).AddSeconds(Waits + 1)), "contract 2: half a minute back meanwhile changes nothing: overdue " + Waits + " seconds after the look");
                c = Running(H, R);
                Look(c, H + 1, R.AddMinutes(1), false);
                Check(!c.Overdue(R.AddMinutes(1).AddSeconds(5)), "lieutenant.task-waits: these are real seconds: many hours of the game in five of them make no answer overdue");
            }

            private void WhatTheClockSays()
            {
                // the words of Due
                FrontClock c = Running();
                c.Add(Piece(H + 1));
                string news = c.Due(H + Gathers, R.AddMinutes(1));
                c.Add(Piece(H + Gathers, true));
                string danger = c.Due(H + Gathers, R.AddMinutes(1));
                Look(c, H + Gathers, R.AddMinutes(1), false);
                c.Failed(R.AddMinutes(2));
                string again = c.Due(H + Gathers, R.AddMinutes(2));
                c = Running();
                string quiet = c.Due(H + Quiet, R.AddMinutes(1));
                Check(news == "news" && danger == "danger" && again == "again" && quiet == "quiet", "contract 2: Due says news, danger, again and quiet, the words of chat.json; found " + Say(news) + ", " + Say(danger) + ", " + Say(again) + ", " + Say(quiet));

                c = Running();
                FrontNews firstDanger = Piece(H + 1, true), firstNews = Piece(H + 1), besides = Piece(H + 1, true);
                foreach (bool ofDanger in new[] { true, false })
                {
                    c = Running();
                    c.Add(ofDanger ? firstDanger : firstNews);
                    Look(c, H + Gathers, R.AddMinutes(1), false);
                    c.Add(besides);
                    c.Failed(R.AddMinutes(4));
                    again = c.Due(H + Gathers, R.AddMinutes(4));
                    string unlike = Wrong(Look(c, H + Gathers, R.AddMinutes(4), false), new[] { besides, ofDanger ? firstDanger : firstNews });
                    c.Failed(R.AddMinutes(8));
                    Check(again == "again" && unlike == null, "contract 2: a look nobody answered, for " + (ofDanger ? "a danger" : "other news") + ", is asked again by that word also when another danger came meanwhile, and that danger is in it, before other news; found " + Say(again) + And(unlike));
                    c.GaveUp();
                    c.Add(Piece(H + 8, true));
                    danger = c.Due(H + 8, R.AddMinutes(9));
                    Check(danger == "danger", "contract 2: after the second failure a new danger is asked by its own word; found " + Say(danger));
                }

                // the answer to an older look comes while a newer one is out
                foreach (string end in new[] { "answered", "failed" })
                {
                    c = Running();
                    FrontNews a1 = Piece(H + 1, true), a2 = Piece(H + 1), b1 = Piece(H + 1, true), b2 = Piece(H + 1);
                    c.Add(a1);
                    c.Add(a2);
                    List<FrontNews> older = Look(c, H + 1, R.AddMinutes(1), false);
                    c.Failed(R.AddMinutes(5));
                    c.Add(b1);
                    c.Add(b2);
                    Look(c, H + 1, R.AddMinutes(5), false);
                    c.Settled(older);
                    string busy = c.Due(H + 1, R.AddMinutes(6)), left = Wrong(Taken(c), new[] { b1, b2 });
                    bool waits = c.DangerWaits(R.AddMinutes(6)), over = c.Overdue(R.AddMinutes(5).AddSeconds(Waits - 1)) || !c.Overdue(R.AddMinutes(5).AddSeconds(Waits + 1));
                    Check(busy == null && left == null && waits && !over, "contract 2: Settled, the answer to an older look: its news is settled, the clock goes on waiting for the newer one as long as before, and what only that one had stays; found due " + Say(busy)
                          + ", a danger waits " + waits + And(left));
                    if (end == "answered") c.Answered();
                    else c.Failed(R.AddMinutes(9));
                    string rest = Wrong(Look(c, H + 2, R.AddMinutes(10)), end == "answered" ? new FrontNews[0] : new[] { b1, b2 });
                    Check(rest == null, "contract 2: Settled, then the newer look is " + end + ": " + (end == "answered" ? "nothing is left" : "only what the older answer hadn't settled comes again") + And(rest));
                }
                c = Running();
                FrontNews late = Piece(H + 1, true), stands = Piece(H + 2);
                c.Add(late);
                List<FrontNews> first1 = Look(c, H + 1, R.AddMinutes(1), false);
                c.Failed(R.AddMinutes(5));
                Look(c, H + 1, R.AddMinutes(5), false);
                c.Failed(R.AddMinutes(9));
                c.Add(stands);
                c.Settled(first1);
                c.Settled(new List<FrontNews>());
                c.Settled(first1);
                string kept = Wrong(Look(c, H + 1 + Gathers, R.AddMinutes(10)), new[] { stands });
                Check(kept == null, "contract 2: the answer to a look that was given up settles its news as well, a second time and with nothing in it it does nothing, and what came since stands" + And(kept));

                // the number of a danger
                c = new FrontClock();
                var bad = new List<string>();
                var numbers = new List<int> { c.Danger };
                for (int i = 0; i < 40; i++)
                {
                    int was = c.Danger;
                    bool d = i % 3 == 0;
                    c.Add(Piece(H + i, d));
                    if (d ? numbers.Contains(c.Danger) : c.Danger != was) bad.Add((d ? "danger " : "news ") + i + ": " + was + ", then " + c.Danger);
                    numbers.Add(c.Danger);
                    was = c.Danger;
                    if (i % 4 != 0) continue;
                    Look(c, H + i, R.AddMinutes(3 * i), i % 8 == 0);
                    if (i % 8 != 0) c.Failed(R.AddMinutes(3 * i + 1));
                    if (c.Danger != was) bad.Add("a look changed it: " + was + ", then " + c.Danger);
                }
                Check(bad.Count == 0, "contract 2: Danger is a number no danger before had, and neither other news nor a look changes it" + Found(bad));

                // does a danger wait?
                bool W(FrontClock k, double seconds) => k.DangerWaits(R.AddSeconds(seconds));
                c = Running();
                bool none = W(c, 1);
                c.Add(Piece(H + 1));
                Check(!none && !W(c, 2), "lieutenant.task-slows: neither a front without news nor other news makes a danger wait");
                c.Add(Piece(H + 1, true));
                bool before = W(c, 10);
                Look(c, H + 1, R.AddSeconds(10), false);
                bool asked = W(c, 11) && W(c, 100);
                c.Answered();
                Check(before && asked && !W(c, 101), "lieutenant.task-slows: a danger waits from the moment it comes until its answer is there; found before the look " + before + ", while it is asked " + asked + ", after the answer " + W(c, 101));
                c.Add(Piece(H + 2));
                Look(c, H + 2 + Gathers, R.AddSeconds(200), false);
                Check(!W(c, 201), "lieutenant.task-slows: while other news is being answered no danger waits");
                c.Add(Piece(H + 9, true));
                bool meanwhile = W(c, 210);
                c.Answered();
                bool next = W(c, 220);
                Look(c, H + 9, R.AddSeconds(221));
                Check(meanwhile && next && !W(c, 230), "lieutenant.task-slows: a danger that comes meanwhile waits from then on, over that answer, until its own is there; found " + meanwhile + ", " + next + ", then " + W(c, 230));

                // no answer comes, twice
                c = Running();
                c.Add(Piece(H + 1, true));
                bool early = c.GaveUp();
                Look(c, H + 1, R.AddSeconds(300), false);
                c.Failed(R.AddSeconds(500));
                bool first = c.GaveUp(), still = W(c, 501);
                Look(c, H + 1, R.AddSeconds(502), false);
                bool inBetween = c.GaveUp();
                c.Failed(R.AddSeconds(700));
                bool second = c.GaveUp(), more = c.GaveUp() || c.GaveUp();
                Check(!early && !first && !inBetween && second && !more, "lieutenant.task-no-answer: GaveUp is true once, when the second answer didn't come either; found before " + early + ", after the first " + first + ", while asked again " + inBetween + ", after the second " + second + ", asked again " + more);
                Check(still && !W(c, 701), "lieutenant.task-slows: after the first failure the danger still waits, after the second it doesn't: no answer comes, so the game goes on as I had it; found " + still + " and " + W(c, 701));
                c.Add(Piece(H + 2, true));
                bool anew = W(c, 710);
                Look(c, H + 2, R.AddSeconds(711));
                Check(anew && !W(c, 712) && !c.GaveUp(), "lieutenant.task-slows: the next danger waits again, and its answer ends that; nothing is given up then");
                Look(c, H + 3, R.AddSeconds(800), false);
                c.Failed(R.AddSeconds(900));
                Look(c, H + 3, R.AddSeconds(901), false);
                c.Answered();
                Check(!c.GaveUp(), "lieutenant.task-no-answer: the second answer came after all: nothing was given up");
                Look(c, H + 4, R.AddSeconds(1000), false);
                c.Failed(R.AddSeconds(1200));
                bool one = c.GaveUp();
                Look(c, H + 4, R.AddSeconds(1201), false);
                c.Failed(R.AddSeconds(1400));
                Check(!one && c.GaveUp() && !c.GaveUp(), "lieutenant.task-no-answer: and the next time two in a row fail it is true once more");

                // everything nobody has answered yet
                c = Running();
                FrontNews[] all = { Piece(H + 1, true), Piece(H + 1), Piece(H + 2, true), Piece(H + 2) };
                c.Add(all[1]);
                c.Add(all[0]);
                Look(c, H + 1, R.AddMinutes(1), false);
                c.Add(all[3]);
                c.Add(all[2]);
                string wrong = Wrong(Taken(c), all);
                Check(wrong == null, "contract 2: while an answer is out Take gives all news no answer has come to, what is being asked and what came since, the dangers first" + And(wrong));
                wrong = Wrong(Taken(c), all);
                Check(wrong == null, "contract 2: and the same a second time" + And(wrong));
                c.Answered();
                wrong = Wrong(Look(c, H + 2, R.AddMinutes(2)), new[] { all[2], all[3] });
                Check(wrong == null, "lieutenant.news-none-lost: the answer that then comes was to the first two: the others stand in the next look, though Take had given them meanwhile" + And(wrong));
                c = Running();
                c.Add(Piece(H + 1));
                Look(c, H + 1, R.AddMinutes(1), false);
                FrontNews came = Piece(H + 1, true);
                c.Add(came);
                Taken(c);
                c.Answered();
                string wakes = c.Due(H + 1, R.AddMinutes(2));
                wrong = Wrong(Look(c, H + 1, R.AddMinutes(2)), new[] { came });
                Check(wakes == "danger" && wrong == null, "contract 2: Answered settles the news of the look that is out: a danger that came after it was sent, and that Take has shown, wakes the task again; found " + Say(wakes) + And(wrong));
                c.Add(Piece(H + 2));
                Look(c, H + 2, R.AddMinutes(3), false);
                came = Piece(H + 2);
                c.Add(came);
                Taken(c);
                c.Answered();
                wakes = c.Due(H + 2 + Gathers, R.AddMinutes(4));
                wrong = Wrong(Look(c, H + 2 + Gathers, R.AddMinutes(4)), new[] { came });
                Check(wakes == "news" && wrong == null, "contract 2: other news that came after it was sent wakes it in its time; found " + Say(wakes) + And(wrong));

                // used up
                c = new FrontClock();
                double h = H;
                DateTime real = R;
                Use(c, ref h, ref real, Most, true, bad);
                c.Add(Piece(h, true));
                bool slow = c.DangerWaits(real.AddSeconds(5));
                Pass(c, real.AddSeconds(5), real.AddMinutes(40));
                slow |= c.DangerWaits(real.AddMinutes(40));
                Pass(c, real.AddMinutes(40), R.AddMinutes(100));
                Check(!slow, "lieutenant.task-slows, .task-used-up: a danger that comes when all answers of the hour are gone doesn't slow the game: no answer is on its way to it");
                string due = c.Due(h, R.AddMinutes(100));
                Check(due == "danger" && c.DangerWaits(R.AddMinutes(100)), "lieutenant.task-slows, .task-used-up: once an answer is free again and the danger still stands, it is asked, and the game slows as for any other; found " + Say(due));
                Look(c, h, R.AddMinutes(100), false);
                bool asking = c.DangerWaits(R.AddMinutes(101));
                c.Answered();
                Check(asking && !c.DangerWaits(R.AddMinutes(102)), "lieutenant.task-slows: and until its answer is there");
            }

            /// <summary>Sets settings for as long as what is given runs. A setting that can't be set (a constant) is noted, and what needs it isn't checked.</summary>
            private static void With(Action a, params object[] settings)
            {
                var undo = new List<Action>();
                try
                {
                    for (int i = 0; i < settings.Length; i += 3)
                    {
                        var type = (Type)settings[i];
                        var name = (string)settings[i + 1];
                        double was = FrontWakesUnitShapes.Setting(type, name);
                        if (!FrontWakesUnitShapes.Set(type, name, Convert.ToDouble(settings[i + 2]))) { Note("not checked with another value: " + type.Name + "." + name + " is a constant"); return; }
                        undo.Add(() => FrontWakesUnitShapes.Set(type, name, was));
                    }
                    a();
                }
                finally { foreach (Action u in undo) u(); }
            }

            private static void Value(Type type, string name, double want, string entry)
            {
                double found = FrontWakesUnitShapes.Setting(type, name);
                Check(found == want, "lieutenant." + entry + ": " + type.Name + "." + name + " is " + N(want) + " unless I set it; found " + N(found));
            }

            private void ClockSettings()
            {
                Type t = typeof(FrontClock);
                Value(t, "GathersHours", Gathers, "task-gathers-news");
                Value(t, "QuietHours", Quiet, "task-quiet");
                Value(t, "AnswersAnHour", Most, "task-answers-an-hour");
                Value(t, "KeptForDanger", Kept, "task-kept-for-danger");
                Value(t, "WaitsSeconds", Waits, "task-waits");
                With(() =>
                {
                    FrontClock c = Running();
                    c.Add(Piece(H + 1));
                    Check(c.Due(H + 2.75, R.AddMinutes(1)) == null && c.Due(H + 3, R.AddMinutes(1)) != null, "lieutenant.task-gathers-news: set to 3, other news comes after 3 hours");
                    c = Running();
                    Check(c.Due(H + 9.75, R.AddMinutes(1)) == null && c.Due(H + 10, R.AddMinutes(1)) != null, "lieutenant.task-quiet: set to 10, a quiet front is looked at after 10 hours");
                }, t, "GathersHours", 3, t, "QuietHours", 10);
                With(() =>
                {
                    var c = new FrontClock();
                    var bad = new List<string>();
                    double h = H;
                    DateTime real = R;
                    int all = c.Left(R);
                    Look(c, h, real);
                    Use(c, ref h, ref real, 4, false, bad);
                    c.Add(Piece(h + 1));
                    h += Quiet + 1;
                    bool other = c.Due(h, real) != null;
                    Use2(c, ref h, ref real, 2, bad);
                    c.Add(Piece(h, true));
                    Check(all == 7 && !other && bad.Count == 0 && c.Left(real) == 0 && c.Due(h, real) == null, "lieutenant.task-answers-an-hour, .task-kept-for-danger: set to 7 with 2 kept, other news gets five answers and danger the last two; found " + all + " at first" + (other ? ", other news due with two left" : "") + Found(bad));
                }, t, "AnswersAnHour", 7, t, "KeptForDanger", 2);
                With(() =>
                {
                    FrontClock c = Running();
                    for (int i = 0; i < Most - 2; i++) Look(c, H + 1, R.AddSeconds(i + 1));
                    c.Add(Piece(H + 1));
                    Check(c.Left(R.AddMinutes(1)) == 1 && c.Due(H + 1 + Gathers, R.AddMinutes(1)) != null, "lieutenant.task-kept-for-danger: set to 0, other news gets the last answer too");
                }, t, "KeptForDanger", 0);
                With(() =>
                {
                    FrontClock c = Running();
                    Look(c, H + 1, R.AddMinutes(1), false);
                    Check(!c.Overdue(R.AddMinutes(1).AddSeconds(29)) && c.Overdue(R.AddMinutes(1).AddSeconds(31)), "lieutenant.task-waits: set to 30, an answer is overdue after 30 seconds");
                }, t, "WaitsSeconds", 30);
            }

            /// <summary>Looks for dangers that also bring the other news which had to wait.</summary>
            private void Use2(FrontClock c, ref double hours, ref DateTime real, int looks, List<string> bad)
            {
                for (int i = 0; i < looks; i++)
                {
                    hours += 0.5;
                    real = real.AddSeconds(30);
                    c.Add(Piece(hours, true));
                    if (c.Due(hours, real) == null) bad.Add("danger " + (i + 1) + " not due");
                    Look(c, hours, real);
                }
            }

            // ---------- looks by chance ----------

            /// <summary>The clock as I read the entries. One thing they leave open: whether danger uses the ten answers that are kept for it first, so that other news can still have its twenty.</summary>
            private sealed class Reading
            {
                public bool Apart;
                private readonly List<KeyValuePair<DateTime, bool>> _looks = new List<KeyValuePair<DateTime, bool>>();
                public long Steps;
                public string Why;

                public string Words => Apart ? "danger uses the ten kept for it first" : "with ten left only danger wakes, whatever used the others";

                /// <summary>A new front, or a clock that was set back by more than a minute.</summary>
                public void New() => _looks.Clear();

                private void Count(DateTime real, out int other, out int danger)
                {
                    other = danger = 0;
                    foreach (KeyValuePair<DateTime, bool> l in _looks)
                        if (real - l.Key >= TimeSpan.FromHours(1)) continue;
                        else if (l.Value) danger++;
                        else other++;
                }

                public int Left(DateTime real)
                {
                    Count(real, out int other, out int danger);
                    return Math.Max(0, Most - other - danger);
                }

                /// <summary>since: hours since the last look; again: that look's answer failed, and it has not been asked once more yet.</summary>
                public bool Due(double since, bool danger, bool any, bool again, DateTime real)
                {
                    Count(real, out int otherLooks, out int dangerLooks);
                    int left = Most - otherLooks - dangerLooks;
                    if (danger) return left > 0;
                    bool free = Apart ? otherLooks < Most - Kept && left > Math.Max(0, Kept - dangerLooks) : left > Kept;
                    return free && (again || since >= Quiet || any && since >= Gathers);
                }

                public void Looked(DateTime real, bool danger)
                {
                    _looks.RemoveAll(l => real - l.Key >= TimeSpan.FromHours(1));
                    _looks.Add(new KeyValuePair<DateTime, bool>(real, danger));
                }
            }

            private void LooksByChance()
            {
                var readings = new List<Reading> { new Reading(), new Reading { Apart = true } };
                List<Reading> alive = readings.ToList();
                var rnd = new Random(1230);
                var lost = new List<string>();
                var told = new List<string>();
                var said = new List<string>();
                int runs = 160, looks = 0, dry = 0, failed = 0, back = 0;
                long steps = 0;
                double gameHours = 0, realHours = 0;

                for (int run = 0; run < runs; run++)
                {
                    var c = new FrontClock();
                    foreach (Reading r in alive) r.New();
                    double hours = 1000 + rnd.Next(0, 40000) * 0.25, last = hours, from = hours;
                    DateTime real = R.AddSeconds(rnd.Next(0, 80000)).AddMilliseconds(rnd.Next(1, 999)), start = real;
                    Look(c, hours, real);
                    foreach (Reading r in alive) r.Looked(real, false);
                    var pending = new List<FrontNews>();
                    int inARow = 0;   // answers that failed since the last one that came
                    int pace = 0, leftBefore = Most;
                    bool mayTell = true;   // answers have been there since I was told last
                    DateTime newest = real;

                    void Kill(Func<Reading, string> why)
                    {
                        steps++;
                        foreach (Reading r in alive.ToList())
                        {
                            string w = why(r);
                            if (w == null) { r.Steps++; continue; }
                            r.Why = "front " + run + ", real time +" + (real - start).ToString(@"d\.hh\:mm\:ss") + ", hour +" + N(hours - from) + ": " + w;
                            alive.Remove(r);
                        }
                    }
                    void Come(int most)
                    {
                        for (int i = rnd.Next(0, most + 1); i > 0; i--)
                        {
                            FrontNews n = Piece(hours - rnd.Next(0, 5) * 0.25, rnd.Next(3) == 0);
                            pending.Add(n);
                            c.Add(n);
                        }
                    }

                    for (int step = 0; step < 450 && alive.Count > 0; step++)
                    {
                        if (step % 90 == 0) pace = rnd.Next(4);   // a stretch of the game: slow, usual, on fast-forward, a crowded front
                        DateTime seen = real;
                        real = real.AddMilliseconds(pace == 3 ? rnd.Next(3000, 40000) : rnd.Next(8000, 240000));
                        hours += pace == 0 ? rnd.Next(0, 3) * 0.25 : pace == 2 ? rnd.Next(0, 10) : rnd.Next(0, 9) * 0.25;
                        if (rnd.Next(150) == 0) hours += 45;
                        if (rnd.Next(150) == 0) real = Pass(c, real, real.AddMinutes(rnd.Next(60, 600)));
                        if (rnd.Next(120) == 0)   // the clock is set back: all is counted anew
                        {
                            real = seen.AddMinutes(rnd.Next(4) == 0 ? -1440 : -60);
                            foreach (Reading r in alive) r.New();
                            newest = real;
                            back++;
                        }
                        else if (real >= newest && rnd.Next(40) == 0) real = real.AddSeconds(-rnd.Next(5, 46));   // it is put right by some seconds: nothing changes
                        if (real > newest) newest = real;
                        if (pace == 3 ? rnd.Next(4) > 0 : rnd.Next(4) == 0) Come(3);

                        int left = c.Left(real);
                        bool up = c.UsedUp(real);
                        Kill(r => r.Left(real) == left ? null : left + " answers left, not " + r.Left(real));
                        if (left > 0) mayTell = true;
                        if (up && left > 0) told.Add("told that all are used up with " + left + " left");
                        if (up && !mayTell) told.Add("told twice without an answer between");
                        if (up) mayTell = false;
                        if (left == 0 && leftBefore > 0) dry++;
                        leftBefore = left;

                        bool danger = pending.Any(n => n.Danger);
                        double since = hours - last;
                        string due = c.Due(hours, real);
                        // a look that failed twice waits for its next news, and that is always a danger here
                        bool again = inARow == 1;
                        Kill(r => r.Due(since, danger, pending.Count > 0, again, real) == (due != null) ? null : (due != null ? "due" : "not due") + (again ? " once more" : "") + " with " + left + " left, " + N(since) + " hours after the last look, " + (danger ? "a danger" : pending.Count > 0 ? "other news" : "no news") + " waiting");
                        if (due != null)
                        {
                            // after one that was given up, whether the next look's first failure is its own is open: then either word
                            string word = again ? "again" : danger ? "danger" : pending.Count > 0 && since >= Gathers ? "news" : "quiet";
                            if (due != word && !(inARow > 1 && due == "again")) said.Add("Due says " + due + ", not " + word);
                        }
                        if (c.DangerWaits(real) != (danger && left > 0)) said.Add("a danger waits: " + c.DangerWaits(real) + ", with " + (danger ? "one" : "none") + " among the news and " + left + " answers left");
                        bool words = due == null && left > 0 && rnd.Next(40) == 0;   // words of mine for the task
                        if (due == null && !words) continue;

                        List<FrontNews> got = Taken(c);
                        looks++;
                        string wrong = Wrong(got, pending);
                        if (wrong != null) lost.Add("front " + run + ", look at hour +" + N(hours - from) + ": " + wrong);
                        c.Looked(hours, real);
                        foreach (Reading r in alive) r.Looked(real, danger);
                        bool onceMore = again && !words;
                        last = hours;
                        List<FrontNews> shown = pending.ToList();
                        pending.Clear();
                        if (rnd.Next(2) == 0)
                        {
                            real = real.AddMilliseconds(rnd.Next(1000, 200000));
                            hours += rnd.Next(0, 13) * 0.25;
                            Come(2);
                            string meanwhile = c.Due(hours, real);
                            Kill(r => meanwhile == null ? null : "due while an answer is awaited, " + N(hours - last) + " hours after the look, " + pending.Count + " pieces waiting");
                        }
                        if ((danger || c.Left(real) > 0) && c.DangerWaits(real) != (danger || pending.Any(n => n.Danger))) said.Add("a danger waits while an answer is out: " + c.DangerWaits(real));
                        if (rnd.Next(6) > 0)
                        {
                            c.Answered();
                            if (c.GaveUp()) said.Add("given up though the answer came");
                            inARow = 0;
                            continue;
                        }
                        c.Failed(real);
                        failed++;
                        inARow++;
                        bool gave = c.GaveUp();
                        if (gave && inARow == 1 || !gave && onceMore) said.Add("given up after failure " + inARow + ": " + gave);
                        if (c.GaveUp()) said.Add("given up twice for one failure");
                        bool newDanger = pending.Any(n => n.Danger), nothingNew = onceMore && pending.Count == 0 && hours - last < Gathers;
                        if (onceMore && !newDanger && c.DangerWaits(real)) said.Add("a danger still waits though it was given up");
                        pending.InsertRange(0, shown);
                        if (inARow < 2) continue;
                        string third = c.Due(hours, real);
                        if (nothingNew) Kill(r => third == null ? null : "asked a third time after two answers that failed, without anything new");
                        if (newDanger) continue;
                        FrontNews next = Piece(hours, true);
                        pending.Add(next);
                        c.Add(next);
                    }
                    gameHours += hours - from;
                    realHours += (real - start).TotalHours;
                    if (alive.Count == 0) break;
                }

                Reading best = alive.FirstOrDefault() ?? readings.OrderByDescending(r => r.Steps).First();
                Check(alive.Count > 0, "lieutenant.task-when, .task-gathers-news, .task-quiet, .task-answers-an-hour, .task-kept-for-danger: over " + runs + " fronts by chance (" + N(Math.Round(gameHours)) + " hours of the game, " + N(Math.Round(realHours)) + " real ones, " + back + " times the clock set back, " + looks
                      + " looks, " + steps + " questions) the clock is due exactly when it should be and counts its answers right" + (alive.Count > 0 ? "" : "; it fits " + best.Steps + " times, then not: " + best.Why));
                if (alive.Count > 0) Note("lieutenant.task-kept-for-danger: the code reads it so: " + string.Join("; or ", alive.Select(r => r.Words)));
                Check(lost.Count == 0, "lieutenant.news-none-lost: in all " + looks + " looks (" + failed + " with an answer that failed) each piece of news since the last answer is there once, the danger first" + Found(lost));
                Check(told.Count == 0, "lieutenant.task-used-up: I am told that the answers are used up only when none is left, and never twice without answers between (they ran out " + dry + " times)" + Found(told));
                Check(said.Count == 0, "contract 2: Due's words, DangerWaits and GaveUp fit what happened all through these fronts" + Found(said));
                Check(alive.Count == 0 || dry > 10 && failed > 50, "the checks themselves: chance brought used-up hours (" + dry + ") and failed answers (" + failed + ")");
            }

            // ---------- what is new between two hours ----------

            // My own picture of an hour, handed to the code as a FrontView. The contract names what a view holds, not the types behind it, so it is filled by name (FrontWakesUnitShapes).
            private sealed class Lord
            {
                /// <summary>Party: his party's id, by which the game's news names him; null while he has none. Attacked: the enemy began the fight he is in.</summary>
                public string Id, Name, Party, Besieging;
                public bool InBattle, Attacked, Unknown, Prisoner, Leads = true;   // Unknown: nobody can say who began his fight
                /// <summary>He marches in an army.</summary>
                public bool InArmy;
                public int Men = 400;
                public double Strength = 400, FoodDays = 20, Near;
                public Lord Copy() => (Lord)MemberwiseClone();
            }
            private sealed class Place
            {
                public string Id, Name;
                public bool Ours = true, Besieged, ByUs;
                /// <summary>Besiegers: the strength of those who besiege it; 0 when it isn't known.</summary>
                public double FoodDays = 40, Besiegers;
                public Place Copy() => (Place)MemberwiseClone();
            }
            /// <summary>Enemy lords in sight who stand close to each other: it is their number and their strength together that make a host, not their men.</summary>
            private sealed class Host
            {
                public string Place;
                public string[] Lords = { "Grakmaw", "Bolg", "Ufthak", "Lugdush", "Radbug", "Golfimbul", "Muzgash", "Lagduf" };
                public int Men = 2600;
                public double Strength = 4000;
                public Host Copy() => (Host)MemberwiseClone();
            }
            private sealed class Hour
            {
                public double At = H;
                public List<Lord> Lords = new List<Lord>();
                public List<Place> Places = new List<Place>();
                public List<Host> Hosts = new List<Host>();
                public Lord L(string id) => Lords.First(l => l.Id == id);
                public Place P(string id) => Places.First(p => p.Id == id);
                /// <summary>The next hour, or one after a gap, with what is changed in it.</summary>
                public Hour Then(Action<Hour> change = null, double hours = 1)
                {
                    var n = new Hour { At = At + hours, Lords = Lords.Select(l => l.Copy()).ToList(), Places = Places.Select(p => p.Copy()).ToList(), Hosts = Hosts.Select(h => h.Copy()).ToList() };
                    change?.Invoke(n);
                    return n;
                }
            }

            private const string Hal = "lord_halbarad", Ing = "lord_ingold", Him = "lord_himrion", Fal = "lord_falborn", Other = "lord_theorin";
            private const string Thar = "town_tharbad", Ash = "castle_ashurz", Nan = "town_nanduhirion", Vil = "village_lond", Near = "castle_bree", Gob = "castle_gobel", Fro = "town_framsburg";

            /// <summary>A lord and his party. Its id is another than his own.</summary>
            private static Lord Leads(string id, string name, double strength = 400, int men = 400) => new Lord { Id = id, Name = name, Party = PartyOf(id), Strength = strength, Men = men };
            private static string PartyOf(string lord) => lord.Replace("lord_", "party_of_");

            /// <summary>A calm hour on a front: four lords, two places held, one to take, a village that belongs to it.</summary>
            private static Hour Calm() => new Hour
            {
                Lords = { Leads(Hal, "Halbarad"), Leads(Ing, "Ingold", 400, 380), Leads(Him, "Himrion", 800, 700), Leads(Fal, "Falborn") },
                Places = { new Place { Id = Thar, Name = "Tharbad" }, new Place { Id = Ash, Name = "Ashurz" }, new Place { Id = Nan, Name = "Nanduhirion", Ours = false }, new Place { Id = Vil, Name = "Lond Daer" } }
            };

            /// <summary>The place each of the four besieges when he does: a camp of his own, since the danger of a camp is one for all who lie in it.</summary>
            private static readonly Dictionary<string, string> CampOf = new Dictionary<string, string> { [Hal] = Nan, [Ing] = Near, [Him] = Gob, [Fal] = Fro };

            /// <summary>The same with four sieges of ours going on, a lord in the camp of each: enemies near a lord ring only in a camp, an army or a fight.</summary>
            private static Hour Camped()
            {
                Hour h = Calm();
                h.P(Nan).ByUs = true;
                h.Places.Add(new Place { Id = Near, Name = "Bree", Ours = false, ByUs = true });
                h.Places.Add(new Place { Id = Gob, Name = "Gobel Mirlond", Ours = false, ByUs = true });
                h.Places.Add(new Place { Id = Fro, Name = "Framsburg", Ours = false, ByUs = true });
                foreach (Lord l in h.Lords) l.Besieging = CampOf[l.Id];
                return h;
            }

            private static FrontCard Card(double pullBack = PullBack)
            {
                var card = (FrontCard)Activator.CreateInstance(typeof(FrontCard), true);
                FrontWakesUnitShapes.Fill(card, "Name", "orc front");
                FrontWakesUnitShapes.Fill(card, "Goal", "hold Tharbad and Ashurz, take Nanduhirion");
                FrontWakesUnitShapes.Fill(card, "EndsWhen", "Nanduhirion is ours");
                FrontWakesUnitShapes.Fill(card, "Hold", new[] { Thar, Ash });
                FrontWakesUnitShapes.Fill(card, "Take", new[] { Nan });
                FrontWakesUnitShapes.Fill(card, "Places", new[] { Vil });
                FrontWakesUnitShapes.Fill(card, "Lords", new[] { Hal, Ing, Him, Fal });
                FrontWakesUnitShapes.Fill(card, "PullBack", pullBack);
                FrontWakesUnitShapes.Fill(card, "Stay", 3);
                FrontWakesUnitShapes.Fill(card, "ReportDays", 3.0);
                return card;
            }

            private static FrontView View(Hour h)
            {
                if (h == null) return null;
                var v = (FrontView)Activator.CreateInstance(typeof(FrontView), true);
                FrontWakesUnitShapes.Fill(v, "Hours", h.At);
                FrontWakesUnitShapes.Rows(v, "Lords", h.Lords.Select(l => new KeyValuePair<string, object[]>(l.Id, new object[]
                {
                    "Name", l.Name, "InBattle", l.InBattle, "Besieging", l.Besieging, "Leads", l.Leads, "Prisoner", l.Prisoner, "Men", l.Men, "Strength", l.Strength, "FoodDays", l.FoodDays, "Near", l.Near,
                    "Party", l.Party, "Attacked", !l.InBattle || l.Unknown ? null : (object)l.Attacked, "InArmy", l.InArmy
                })));
                FrontWakesUnitShapes.Rows(v, "Places", h.Places.Select(p => new KeyValuePair<string, object[]>(p.Id, new object[] { "Name", p.Name, "Ours", p.Ours, "Besieged", p.Besieged || p.ByUs, "BesiegedByUs", p.ByUs, "FoodDays", p.FoodDays, "Besiegers", p.Besiegers, "?InArea", true })));
                FrontWakesUnitShapes.Rows(v, "Hosts", h.Hosts.Select(x => new KeyValuePair<string, object[]>(null, new object[] { "Place", x.Place, "Lords", x.Lords, "Men", x.Men, "Strength", x.Strength })));
                return v;
            }

            /// <summary>
            /// What is new now. Before it comes the hour in which all that stands in "before" began, as in the game: so code that remembers what was told last, of a danger or a host, was told of it then.
            /// </summary>
            private static List<FrontNews> New(Hour now, Hour before, FrontCard card = null, params Trigger[] triggers)
            {
                card = card ?? Card();
                FrontWakesUnitReadings.Follow(card, null);
                FrontView last = View(before);
                if (last != null)
                    FrontWakes.Of(last, View(before.Then(h =>
                    {
                        foreach (Lord l in h.Lords)
                        {
                            l.InBattle = l.Attacked = l.Prisoner = false;
                            l.Leads = true;
                            l.Party = PartyOf(l.Id);
                            l.Near = 0;
                            l.FoodDays = 20;
                            if (l.Strength <= 0) l.Strength = l.Men = 400;
                        }
                        foreach (Place p in h.Places) { p.Besieged = p.ByUs = false; p.FoodDays = 40; p.Besiegers = 0; }
                        h.Hosts.Clear();
                    }, -1)), new List<Trigger>(), card);
                return Step(View(now), last, card, triggers);
            }

            private static List<FrontNews> Step(FrontView now, FrontView last, FrontCard card, params Trigger[] triggers)
            {
                foreach (Trigger t in triggers) WakeRules.Sort(t);   // as the realm's hour hands them on: each with its finer kind (Sub)
                IEnumerable<FrontNews> got = FrontWakes.Of(now, last, triggers.ToList(), card);
                return got?.ToList() ?? new List<FrontNews>();
            }

            private static bool About(FrontNews n, Lord l) => n.Lord == l.Id || n.Lord == l.Name || (n.Text ?? "").Contains(l.Name);
            /// <summary>His own news, for counting: a line on somebody else may well name him.</summary>
            private static bool His(FrontNews n, Lord l) => n.Lord != null ? n.Lord == l.Id || n.Lord == l.Name : n.Place == null && About(n, l);
            private static bool About(FrontNews n, Place p) => n.Place == p.Id || n.Place == p.Name || (n.Text ?? "").Contains(p.Name);
            private static string Told(IEnumerable<FrontNews> got) => got.Any() ? string.Join("; ", got.Take(6).Select(n => n.Kind + (n.Danger ? "!" : "") + " " + (n.Lord ?? n.Place ?? "-") + " \"" + n.Text + "\"")) + (got.Count() > 6 ? "; ... " + got.Count() + " in all" : "") : "nothing";

            private void NothingNew()
            {
                Hour a = Calm();
                List<FrontNews> got = New(a.Then(), a);
                Check(got.Count == 0, "lieutenant.task-news: a calm hour after a calm hour has no news; found " + Told(got));
                Hour b = Calm();
                b.L(Hal).InBattle = b.L(Hal).Attacked = true;
                b.L(Ing).Near = 900;
                b.L(Ing).Besieging = Nan;
                b.L(Him).Besieging = Nan;
                Gone(b.L(Fal), true);
                b.P(Thar).Besieged = true;
                b.P(Nan).ByUs = true;
                b.P(Vil).Ours = false;
                b.Hosts.Add(new Host { Place = Ash });
                got = New(b.Then(), b);
                Check(got.Count == 0, "lieutenant.task-danger, .task-news: what only goes on isn't news again each hour: a fight, a siege of ours and one of theirs, enemies past the limit, a lord held prisoner, a host that stands; found " + Told(got));
                got = New(b.Then(n => { n.L(Hal).Men -= 60; n.L(Hal).Strength -= 60; n.L(Ing).Men -= 2; n.L(Him).FoodDays -= 1; n.Hosts[0].Men += 13; n.Hosts[0].Strength += 11; }), b);
                Check(got.Count == 0, "lieutenant.task-news: nor when men fall in that fight, food lasts a day less (19 days) and the host has 13 men more; found " + Told(got));
                got = New(b.Then(null, 45), b);
                Check(got.Count == 0, "lieutenant.task-news: nor after a gap of 45 hours; found " + Told(got));
                Check(New(new Hour { At = H + 1 }, new Hour()).Count == 0, "contract 2: a front with nobody and nothing on it has no news");
            }

            private void Fights()
            {
                Hour a = Calm();
                Hour b = a.Then(n => n.L(Ing).InBattle = true);
                List<FrontNews> got = New(b, a);
                Lord ing = a.L(Ing);
                Check(got.Any(n => n.Kind == "battle" && About(n, ing)), "lieutenant.task-news: a fight of one of its lords is news of the kind battle that names him; found " + Told(got));
                Check(got.All(n => n.Kind == "battle" && About(n, ing) && n.Hours >= a.At && n.Hours <= b.At), "contract 2: there is nothing else beside it, and its hour is one of these two; found " + Told(got));
                Check(got.Any(n => (n.Text ?? "").Contains("Ingold")), "contract 2: his name stands in its words; found " + Told(got));
                Check(got.All(n => !n.Danger), "lieutenant.task-danger: a fight he began himself is no danger; found " + Told(got));
                got = New(b.Then(n => n.L(Ing).InBattle = false), b);
                Check(got.Any(n => n.Kind == "battle" && About(n, ing)) && got.All(n => !n.Danger), "lieutenant.task-news: the end of a fight is news, no danger; found " + Told(got));

                // attacked
                Hour camp = Calm();
                camp.L(Him).Besieging = Nan;
                camp.P(Nan).ByUs = true;
                got = New(camp.Then(n => n.L(Him).InBattle = n.L(Him).Attacked = true), camp);
                Check(got.Any(n => n.Danger && n.Kind == "battle" && About(n, a.L(Him))), "lieutenant.task-danger: a siege camp of it that is attacked is danger, and the news names its lord; found " + Told(got));
                Hour hit = a.Then(n => n.L(Hal).InBattle = n.L(Hal).Attacked = true);
                got = New(hit, a);
                Check(got.Count == 1 && got[0].Danger && got[0].Kind == "battle" && About(got[0], a.L(Hal)), "lieutenant.task-danger: so is an army of it that is attacked, once; found " + Told(got));
                got = New(hit.Then(n => n.L(Hal).InBattle = n.L(Hal).Attacked = false), hit);
                Check(got.Any(n => n.Kind == "battle" && About(n, a.L(Hal))) && got.All(n => !n.Danger), "lieutenant.task-danger: when that fight is over it is news, no danger any more; found " + Told(got));
                got = New(b.Then(n => n.L(Ing).Attacked = true, 6), b);
                Check(got.Any(n => n.Danger && About(n, ing)), "lieutenant.task-danger: a lord in a fight he began who stands in one the enemy began at the next look is attacked now: danger; found " + Told(got));
                got = New(a.Then(n => { n.L(Ing).InBattle = true; n.L(Ing).Near = 900; }), a);
                Check(got.Any(n => n.Kind == "battle" && About(n, ing)) && got.Any(n => n.Danger && About(n, ing)), "lieutenant.task-danger: a fight he began himself, with enemies past his limit within a day's march: the fight is told, and the limit is the danger; found " + Told(got));

                // nobody can say who began it
                got = New(a.Then(n => n.L(Hal).InBattle = n.L(Hal).Unknown = true), a);
                Check(got.Any(n => n.Kind == "battle" && About(n, a.L(Hal))), "lieutenant.task-news: a fight of which nobody knows who began it (Attacked null) is news all the same; found " + Told(got));
                Note("lieutenant.task-danger: such a fight is a danger by itself: " + (got.Any(n => n.Danger) ? "yes" : "no"));
                got = New(a.Then(n => { n.L(Hal).InBattle = n.L(Hal).Unknown = true; n.L(Hal).Near = 900; }), a);
                Check(got.Any(n => n.Danger && About(n, a.L(Hal))), "lieutenant.task-danger: with enemies past his limit it is one; found " + Told(got));

                // a fight that began and ended between the two hours: only the game's own news knows of it
                got = New(a.Then(null, 45), a, null, new Trigger { Hours = H + 20, Kind = "battle", Text = "Battle: Grakmaw (Misty Mountain Orcs) against Halbarad (Kingdom of Arnor and Gondor); Halbarad won. Halbarad lost 31 men." });
                Check(got.Any(n => About(n, a.L(Hal))), "lieutenant.task-news, .task-every-hour: a fight of its lord that began and ended in a gap, so that no view shows it, is told from the game's own news of that battle; found " + Told(got));
                got = New(a.Then(null, 45), a, null, new Trigger { Hours = H + 20, Kind = "battle", Text = "Battle: Grakmaw (Misty Mountain Orcs) against Theorin (Kingdom of Arnor and Gondor); Theorin won." });
                Check(got.Count == 0, "lieutenant.task-news: the same of a lord who isn't on its card is none of its news; found " + Told(got));
            }

            private void Sieges()
            {
                Hour a = Calm();
                foreach (string id in new[] { Thar, Ash })
                {
                    Hour b = a.Then(n => n.P(id).Besieged = true);
                    List<FrontNews> got = New(b, a);
                    Place p = a.P(id);
                    Check(got.Any(n => n.Danger && n.Kind == "siege" && About(n, p) && (n.Text ?? "").Contains(p.Name)), "lieutenant.task-danger: " + p.Name + ", which it holds, is besieged: danger, of the kind siege, with the place's name; found " + Told(got));
                    Check(got.Count <= 1 && got.All(n => n.Kind == "siege" && About(n, p)), "lieutenant.task-news: told once, and nothing else with it; found " + Told(got));
                    got = New(b.Then(n => n.P(id).Besieged = false), b);
                    Check(got.Any(n => (n.Kind == "siege" || n.Kind == "place") && About(n, p)), "lieutenant.task-news: the siege of " + p.Name + " that ends is news; found " + Told(got));
                    Check(got.All(n => !n.Danger), "lieutenant.task-danger: and no danger any more; found " + Told(got));
                    got = New(b.Then(n => { n.P(id).Besieged = false; n.P(id).Ours = false; }), b);
                    Check(got.Any(n => (n.Kind == "place" || n.Kind == "siege") && About(n, p)), "lieutenant.task-news: " + p.Name + " changes hands: news; found " + Told(got));
                }

                Hour s = a.Then(n => { n.P(Nan).ByUs = true; n.L(Him).Besieging = Nan; });
                List<FrontNews> ours = New(s, a);
                Check(ours.Any(n => n.Kind == "siege" && About(n, a.P(Nan))), "lieutenant.task-news: our own siege of a place it may take, when it begins, is news of the kind siege; found " + Told(ours));
                Check(ours.All(n => !n.Danger), "lieutenant.task-danger: but no danger: the place isn't one it holds; found " + Told(ours));
                ours = New(s.Then(n => { n.P(Nan).ByUs = false; n.L(Him).Besieging = null; }), s);
                Check(ours.Any(n => (n.Kind == "siege" || n.Kind == "place") && About(n, a.P(Nan))) && ours.All(n => !n.Danger), "lieutenant.task-news: our siege that ends without the place is news, no danger; found " + Told(ours));
                ours = New(s.Then(n => { n.P(Nan).ByUs = false; n.P(Nan).Ours = true; n.L(Him).Besieging = null; }), s);
                Check(ours.Any(n => (n.Kind == "siege" || n.Kind == "place") && About(n, a.P(Nan))) && ours.All(n => !n.Danger), "lieutenant.task-news: and the place, when it becomes ours, too; found " + Told(ours));
                ours = New(a.Then(n => n.P(Vil).Ours = false), a);
                Check(ours.Any(n => (n.Kind == "place" || n.Kind == "siege") && About(n, a.P(Vil))) && ours.All(n => !n.Danger), "lieutenant.task-news: a place that changes hands without a siege, one that only belongs to the front, is news, no danger; found " + Told(ours));
                ours = New(a.Then(n => n.P(Vil).Besieged = true), a);
                Check(ours.Any(n => n.Kind == "siege" && About(n, a.P(Vil))), "lieutenant.task-news: a siege of a place that only belongs to the front is news; found " + Told(ours));
                Check(ours.All(n => !n.Danger), "lieutenant.task-danger: danger is a siege of a place it holds, and of none else; found " + Told(ours));

                // a castle that isn't on the card but stands in the view: FrontWakes is told no places on the map, so what the view holds is the area
                Hour wide = Calm();
                wide.Places.Add(new Place { Id = Near, Name = "Bree" });
                Place bree = wide.P(Near);
                ours = New(wide.Then(n => n.P(Near).Besieged = true), wide);
                Check(ours.Any(n => n.Kind == "siege" && About(n, bree)) && ours.All(n => !n.Danger), "lieutenant.task-area: a castle of its area that isn't on the card, besieged by them, is news, no danger; found " + Told(ours));
                ours = New(wide.Then(n => n.P(Near).Ours = false), wide);
                Check(ours.Any(n => (n.Kind == "place" || n.Kind == "siege") && About(n, bree)), "lieutenant.task-area: and so is its loss; found " + Told(ours));
                ours = New(wide.Then(n => n.Hosts.Add(new Host { Place = Near })), wide);
                Check(ours.Any(n => n.Kind == "host" && About(n, bree)), "lieutenant.task-area: and a host that gathers near it; found " + Told(ours));

                // a place it held and lost, which we now besiege ourselves
                Hour lost = Calm();
                lost.P(Ash).Ours = false;
                ours = New(lost.Then(n => { n.P(Ash).ByUs = true; n.L(Him).Besieging = Ash; }), lost);
                Check(ours.Any(n => n.Kind == "siege" && About(n, a.P(Ash))) && ours.All(n => !n.Danger), "lieutenant.task-danger: a place it was to hold and lost, which we besiege to have it back: news, but no danger; found " + Told(ours));
                Hour t = Calm();
                t.P(Nan).Ours = true;
                ours = New(t.Then(n => n.P(Nan).Besieged = true), t);
                Check(ours.Any(n => n.Kind == "siege" && About(n, a.P(Nan))), "lieutenant.task-news: a place it took, besieged by them, is news; found " + Told(ours));
                Note("lieutenant.task-danger: Nanduhirion stands under \"take\", was taken and is besieged by them; danger: " + (ours.Any(n => n.Danger) ? "yes" : "no"));

                // a second one while the first goes on
                Hour one = a.Then(n => n.P(Thar).Besieged = true);
                ours = New(one.Then(n => n.P(Ash).Besieged = true), one);
                Check(ours.Count == 1 && ours[0].Danger && About(ours[0], a.P(Ash)), "lieutenant.task-danger: another place besieged while the first still is: a new danger, for that place alone; found " + Told(ours));

                // began and ended in a gap
                ours = New(a.Then(null, 45), a, null, new Trigger { Hours = H + 5, Kind = "besieged", Party = "party_grakmaw", Place = Thar, Text = "Tharbad is besieged by Grakmaw (Misty Mountain Orcs), 1,900 men." },
                           new Trigger { Hours = H + 30, Kind = "siege_ended", Place = Thar, Text = "The siege of Tharbad was lifted." });
                Check(ours.Any(n => About(n, a.P(Thar))), "lieutenant.task-news, .task-every-hour: a siege in its area that began and ended in a gap is told from the game's own news; found " + Told(ours));
                ours = New(one, a, null, new Trigger { Hours = H + 1, Kind = "besieged", Party = "party_grakmaw", Place = Thar, Text = "Tharbad is besieged by Grakmaw (Misty Mountain Orcs), 1,900 men." });
                Check(ours.Any(n => n.Danger && About(n, a.P(Thar))), "lieutenant.task-danger: a siege that both the view and the game's news show is a danger as well; found " + Told(ours));
                Note("lieutenant.task-news: a siege shown by the view and by the game's own news makes " + ours.Count + " pieces");
            }

            private void Hosts()
            {
                Hour a = Calm();
                Hour b = a.Then(n => n.Hosts.Add(new Host { Place = Ash }));
                List<FrontNews> got = New(b, a);
                Check(got.Count == 1 && got[0].Kind == "host" && About(got[0], a.P(Ash)) && (got[0].Text ?? "").Contains("Ashurz"), "lieutenant.task-news: a host that gathers near a place of the front is news of the kind host, once, with the place's name; found " + Told(got));
                Check(got.All(n => !n.Danger), "lieutenant.task-danger: a host by itself is no danger yet; found " + Told(got));
                got = New(a.Then(n => n.Hosts.Add(new Host { Place = Ash, Men = 240 })), a);
                Check(got.Any(n => n.Kind == "host" && About(n, a.P(Ash))), "lieutenant.task-host: eight lords with a strength of 4,000 are a host however few their men are (240 here); found " + Told(got));
                Hour c = b.Then(n => n.Hosts.Add(new Host { Place = Nan, Men = 900, Strength = 3000 }));
                got = New(c, b);
                Check(got.Count == 1 && got[0].Kind == "host" && About(got[0], a.P(Nan)), "lieutenant.task-news: a second host near another place, while the first stands: news of the second alone; found " + Told(got));
                got = New(a.Then(n => { n.Hosts.Add(new Host { Place = Ash }); n.Hosts.Add(new Host { Place = Thar, Men = 3100, Strength = 5200 }); }), a);
                Check(got.Any(n => n.Kind == "host" && About(n, a.P(Ash))) && got.Any(n => n.Kind == "host" && About(n, a.P(Thar))), "lieutenant.task-news: two hosts in the same hour are both named; found " + Told(got));
                var bad = new List<string>();
                Hour h = b;
                foreach (int men in new[] { 2604, 2591, 2613, 2606, 2589, 2600 })
                {
                    Hour n = h.Then(x => { x.Hosts[0].Men = men; x.Hosts[0].Strength = 4000 + (men - 2600) * 1.5; });
                    got = New(n, h);
                    if (got.Count > 0) bad.Add(men + " men: " + Told(got));
                    h = n;
                }
                Check(bad.Count == 0, "lieutenant.task-news: a host that stands there for six hours, a little stronger or weaker each hour, has gathered once, not each hour" + Found(bad));
                got = New(c.Then(n => n.Hosts.Reverse()), c);
                Check(got.Count == 0, "lieutenant.task-news: the same two hosts named in another order are nothing new; found " + Told(got));
                got = New(b.Then(n => { n.Hosts[0].Men = 9000; n.Hosts[0].Strength = 7999; n.Hosts[0].Lords = n.Hosts[0].Lords.Concat(n.Hosts[0].Lords.Select(x => x + " the Younger")).ToArray(); }), b);
                Check(got.Count == 0, "lieutenant.task-told-again: a host that grows from 4,000 to 7,999 is still the same, whatever its men and lords are; found " + Told(got));
                got = New(b.Then(n => n.Hosts[0].Strength = 8000), b);
                Check(got.Count == 1 && got[0].Kind == "host" && !got[0].Danger && About(got[0], a.P(Ash)), "lieutenant.task-told-again: grown to twice its strength it is told again, once, no danger; found " + Told(got));
                Note("lieutenant.task-host, a host that goes from Ashurz to Tharbad: " + Told(New(b.Then(n => n.Hosts[0].Place = Thar), b)));
                got = New(b.Then(n => n.Hosts.Clear()), b);
                Check(got.Count == 1 && got[0].Kind == "host" && !got[0].Danger && About(got[0], a.P(Ash)), "lieutenant.task-news: a host that breaks up is news of the kind host, once, no danger; found " + Told(got));
                Hour gone = b.Then(n => n.Hosts.Clear());
                got = New(gone.Then(n => n.Hosts.Add(new Host { Place = Ash })), gone);
                Check(got.Any(n => n.Kind == "host" && About(n, a.P(Ash))), "lieutenant.task-news: one that was gone and gathers there again is news again; found " + Told(got));
            }

            private static void Gone(Lord l, bool prisoner)
            {
                l.Prisoner = prisoner;
                l.Leads = l.InBattle = l.Attacked = l.InArmy = false;
                l.Besieging = l.Party = null;
                l.Men = 0;
                l.Strength = l.Near = l.FoodDays = 0;
            }

            private void LordsAndFood()
            {
                Hour a = Calm();
                Hour b = a.Then(n => Gone(n.L(Hal), true));
                List<FrontNews> got = New(b, a);
                Check(got.Any(n => n.Kind == "lord" && About(n, a.L(Hal)) && (n.Text ?? "").Contains("Halbarad")), "lieutenant.task-news: a lord of it who is taken prisoner is news of the kind lord, with his name; found " + Told(got));
                Check(got.All(n => !n.Danger && n.Kind != "limit"), "lieutenant.task-danger: with no men and no enemies in reach he is past no limit; found " + Told(got));
                got = New(b.Then(), b);
                Check(got.Count == 0, "lieutenant.task-news: and in the hours he stays a prisoner nothing more is told; found " + Told(got));
                Hour beaten = a.Then(n => Gone(n.L(Ing), false));
                got = New(beaten, a);
                Check(got.Any(n => n.Kind == "lord" && About(n, a.L(Ing))) && got.All(n => !n.Danger), "lieutenant.task-news: a lord of it who is beaten and leads no party any more, though nobody holds him, is news of the kind lord; found " + Told(got));
                got = New(beaten.Then(n => n.L(Ing).Prisoner = true), beaten);
                Check(got.Any(n => n.Kind == "lord" && About(n, a.L(Ing))), "lieutenant.task-news: and when he is taken some hours later, that is news again; found " + Told(got));
                Hour f = a.Then(n => n.L(Hal).InBattle = true);
                got = New(f.Then(n => Gone(n.L(Hal), true)), f);
                Check(got.Any(n => n.Kind == "lord" && About(n, a.L(Hal))), "lieutenant.task-news: a lord taken at the end of his fight: that he is taken is told; found " + Told(got));
                got = New(b.Then(n => { Lord l = n.L(Hal); l.Prisoner = false; l.Leads = true; l.Party = PartyOf(Hal); l.Men = 40; l.Strength = 40; l.FoodDays = 12; }), b);
                Check(got.All(n => !n.Danger), "lieutenant.task-danger: a lord who leads a party again, with no enemies near, is no danger; found " + Told(got));
                Note("lieutenant.task-news: a lord who leads a party again: " + Told(got));

                // food
                foreach (double days in new[] { 0, 1.4, 2 })
                {
                    Hour hungry = a.Then(n => n.L(Him).FoodDays = days);
                    got = New(hungry, a);
                    Check(got.Count == 1 && got[0].Kind == "food" && About(got[0], a.L(Him)) && !got[0].Danger, "lieutenant.task-food-lord: a lord's food runs out: " + N(days) + " days left is news of the kind food, once, no danger; found " + Told(got));
                    got = New(hungry.Then(n => n.L(Him).FoodDays = Math.Max(0, days - 1), 24), hungry);
                    Check(got.Count == 0, "lieutenant.task-told-again: and isn't told again while it goes on; found " + Told(got));
                }
                foreach (double days in new double[] { 3, 19 })
                {
                    got = New(a.Then(n => n.L(Him).FoodDays = days), a);
                    Check(got.Count == 0, "lieutenant.task-food-lord: food for " + N(days) + " days doesn't run out; found " + Told(got));
                }
                var tells = new List<double>();
                Hour x = a;
                FrontCard card = Card();
                FrontWakesUnitReadings.Follow(card, null);
                FrontView last = View(a);
                foreach (double days in Enumerable.Range(0, 40).Select(i => 19.5 - i * 0.5).Concat(new double[] { 9, 6, 3, 1, 0 }))
                {
                    x = x.Then(n => n.L(Him).FoodDays = Math.Max(0, days), 12);
                    FrontView now = View(x);
                    if (Step(now, last, card).Any(n => n.Kind == "food")) tells.Add(days);
                    last = now;
                }
                Check(tells.Count == 2 && tells[0] >= 1.5 && tells[0] <= 2.5 && tells[1] == 1, "lieutenant.task-food-lord: food that goes down by half a day at a time from 20 days to none is told once, at two, and once more after he has bought some and it runs out again; told at "
                      + (tells.Count == 0 ? "no step" : string.Join(", ", tells.Take(6).Select(N)) + " days"));

                // a place besieged, and what it still has to eat
                Hour shut = a.Then(n => { n.P(Thar).Besieged = true; n.P(Thar).FoodDays = 9; });
                Place thar = a.P(Thar);
                foreach (double days in new double[] { 0, 3 })
                {
                    Hour less = shut.Then(n => n.P(Thar).FoodDays = days);
                    got = New(less, shut);
                    Check(got.Count == 1 && got[0].Kind == "food" && About(got[0], thar) && !got[0].Danger, "lieutenant.task-food-place: a besieged place of ours with food for " + N(days) + " days: news of the kind food, once, no danger; found " + Told(got));
                    got = New(less.Then(n => n.P(Thar).FoodDays = Math.Max(0, days - 1), 24), less);
                    Check(got.Count == 0, "lieutenant.task-told-again: not again while it goes on; found " + Told(got));
                }
                got = New(shut.Then(n => n.P(Thar).FoodDays = 4), shut);
                Check(got.Count == 0, "lieutenant.task-food-place: food for four days doesn't run out; found " + Told(got));
                got = New(a.Then(n => n.P(Thar).FoodDays = 1), a);
                Check(got.Count == 0, "lieutenant.task-food-place: nor is it told of a place that nobody besieges; found " + Told(got));
                got = New(a.Then(n => { n.P(Nan).ByUs = true; n.P(Nan).FoodDays = 1; }), a);
                Check(got.All(n => n.Kind != "food"), "lieutenant.task-food-place: nor of a place of theirs that we besiege; found " + Told(got));
                Hour poor = Calm();
                poor.P(Ash).FoodDays = 2;
                got = New(poor.Then(n => n.P(Ash).Besieged = true), poor);
                Check(got.Any(n => n.Kind == "food" && About(n, a.P(Ash))) && got.Any(n => n.Danger && n.Kind == "siege"), "lieutenant.task-food-place: a place with food for two days is besieged: the siege is told, and the food; found " + Told(got));
            }

            private void ToldAgain()
            {
                // a danger: it counts from what was told last, not from the hour before
                Hour a = Camped();
                Lord hal = a.L(Hal);
                Hour c = a.Then(n => n.L(Hal).Near = 320);
                List<FrontNews> w = New(c.Then(n => n.L(Hal).Near = 639), c);
                Check(w.Count == 0, "lieutenant.task-told-again: enemies of 320 were told; 639 is less than twice that, the same danger; found " + Told(w));
                foreach (double near in new double[] { 640, 3200 })
                {
                    w = New(c.Then(n => n.L(Hal).Near = near), c);
                    Check(w.Count == 1 && w[0].Danger && About(w[0], hal), "lieutenant.task-told-again: enemies who have grown from 320 to " + N(near) + ", twice what was told or more, are told again as a danger, once; found " + Told(w));
                }
                // by the enemies' strength, not by its share of ours
                w = New(c.Then(n => n.L(Hal).Strength = n.L(Hal).Men = 200), c);
                Check(w.Count == 0, "lieutenant.task-grown: he loses half his men and the enemies stay as they were told, 320: twice the share, but the same danger; found " + Told(w));
                w = New(c.Then(n => { n.L(Hal).Strength = n.L(Hal).Men = 800; n.L(Hal).Near = 640; }), c);
                Check(w.Count == 1 && w[0].Danger && About(w[0], hal), "lieutenant.task-grown: the enemies are twice what was told, and so is he: told again; found " + Told(w));
                w = New(c.Then(n => { n.L(Hal).Strength = n.L(Hal).Men = 100; n.L(Hal).Near = 639; }), c);
                Check(w.Count == 0, "lieutenant.task-grown: just under twice what was told, while he has only a quarter left: the same danger; found " + Told(w));
                List<double> Dangers(IEnumerable<double> nears, FrontCard card, Action<Hour, double> set, Func<FrontNews, bool> which)
                {
                    FrontWakesUnitReadings.Follow(card, null);   // a task that begins now
                    Hour go = a;
                    FrontView seen = View(a);
                    var told = new List<double>();
                    foreach (double near in nears)
                    {
                        go = go.Then(n => set(n, near));
                        FrontView now = View(go);
                        List<FrontNews> got = Step(now, seen, card);
                        int times = got.Count(which);
                        for (int i = 0; i < times; i++) told.Add(near);
                        seen = now;
                    }
                    return told;
                }
                void OfDanger(string what, double[] nears, params double[] want)
                {
                    List<double> told = Dangers(nears, Card(), (h, v) => h.L(Hal).Near = v, n => n.Danger && About(n, hal));
                    Check(told.SequenceEqual(want), "lieutenant.task-told-again: a danger, " + what + ": told at " + string.Join(", ", want.Select(N)) + "; found " + (told.Count == 0 ? "nothing" : string.Join(", ", told.Select(N))));
                }
                OfDanger("slow growth over many hours", new double[] { 200, 320, 400, 500, 600, 635, 640, 700, 900, 1100, 1270, 1280, 1300, 2000, 2559, 2560 }, 320, 640, 1280, 2560);
                OfDanger("growth and shrinking, never below the limit", new double[] { 300, 500, 310, 590, 305, 599, 600, 301, 1100, 400, 1199, 1200 }, 300, 600, 1200);
                OfDanger("over in between", new double[] { 400, 100, 400, 299, 300, 450, 0, 2000, 3999, 200, 350 }, 400, 400, 300, 2000, 350);
                OfDanger("a big one that shrinks and stays", new double[] { 4000, 3000, 2000, 1000, 500, 900, 1900, 4100, 7999, 8000 }, 4000, 8000);
                double[] slow = Enumerable.Range(0, 1200).Select(i => 300.0 + i).ToArray();
                OfDanger("one more each hour for fifty days", slow, 300, 600, 1200);

                void OfHost(string what, double[] strengths, params double[] want)
                {
                    List<double> told = Dangers(strengths, Card(), (h, v) => { h.Hosts.Clear(); if (v > 0) h.Hosts.Add(new Host { Place = Ash, Strength = v }); }, n => n.Kind == "host" && !n.Danger && About(n, a.P(Ash)));
                    Check(told.SequenceEqual(want), "lieutenant.task-told-again: a host, " + what + " (0: it broke up): told at " + string.Join(", ", want.Select(N)) + "; found " + (told.Count == 0 ? "nothing" : string.Join(", ", told.Select(N))));
                }
                OfHost("slow growth over many hours", new double[] { 3000, 3500, 4200, 5000, 5999, 6000, 7000, 9000, 11000, 11999, 12000 }, 3000, 6000, 12000);
                OfHost("growth and shrinking", new double[] { 4000, 7000, 3000, 7900, 2500, 8000, 5000, 15999 }, 4000, 8000);
                OfHost("broken up in between", new double[] { 4000, 0, 0, 3000, 5999, 0, 4000 }, 4000, 0, 3000, 0, 4000);

                void OfSiege(string what, string id, double[] strengths, params double[] want)
                {
                    Place held = a.P(id);
                    List<double> told = Dangers(strengths, Card(), (h, v) => { h.P(id).Besieged = v > 0; h.P(id).Besiegers = v; }, n => n.Danger && n.Kind == "siege" && About(n, held));
                    Check(told.SequenceEqual(want), "lieutenant.task-told-again: the siege of " + held.Name + ", " + what + " (0: it was over): told as danger with besiegers of " + (want.Length == 0 ? "no strength" : string.Join(", ", want.Select(N))) + "; found "
                          + (told.Count == 0 ? "nothing" : string.Join(", ", told.Select(N))));
                }
                OfSiege("which it holds, slow growth", Ash, new double[] { 2000, 2500, 3200, 3999, 4000, 5000, 7999, 8000, 8100 }, 2000, 4000, 8000);
                OfSiege("which it holds, growth and shrinking", Ash, new double[] { 3000, 5900, 1000, 2100, 5999, 6000, 2000 }, 3000, 6000);
                OfSiege("which it holds, over in between", Thar, new double[] { 3000, 0, 1000, 1900, 0, 0, 1000 }, 3000, 1000, 1000);
                OfSiege("which only belongs to the front", Vil, new double[] { 1000, 2000, 9000 });

                // besiegers whose strength isn't known
                foreach (double[] known in new[] { new double[] { 0, 0, 0, 0, 0, 0, 0, 0 }, new double[] { 0, 0, 3000, 0, 3000, 0, 3000, 3000 }, new double[] { 3000, 0, 3000, 0, 3000, 0, 3000, 0 } })
                {
                    List<double> rang = Dangers(known, Card(), (h, v) => { h.P(Ash).Besieged = true; h.P(Ash).Besiegers = v; }, n => n.Danger && About(n, a.P(Ash)));
                    Check(rang.Count >= 1 && rang.Count <= 2, "lieutenant.task-told-again: the siege of Ashurz for eight hours, with besiegers of " + string.Join(", ", known.Select(N)) + " (0: not known): it is told, but doesn't ring every hour; found " + rang.Count + " times");
                }

                // the other things that last: once, and again only after they were over
                var saw = new List<string>();
                Hour h2 = a;
                FrontView before = View(a);
                FrontCard one = Card();
                FrontWakesUnitReadings.Follow(one, null);
                foreach (bool on in new[] { true, true, true, false, false, true, true })
                {
                    h2 = h2.Then(n => { n.P(Thar).Besieged = on; n.L(Hal).InBattle = n.L(Hal).Attacked = on; });
                    FrontView now = View(h2);
                    saw.Add(Step(now, before, one).Count(n => n.Danger).ToString());
                    before = now;
                }
                Check(string.Join("", saw) == "2000020", "lieutenant.task-told-again: a siege of a held place and an attack that last three hours, end and begin again: two dangers in the first hour and two in the sixth; found " + string.Join(" ", saw));

                // two lords, each with his own measure
                FrontCard both = Card();
                FrontWakesUnitReadings.Follow(both, null);
                Hour g = a;
                before = View(a);
                var names = new List<string>();
                foreach (double[] v in new[] { new double[] { 400, 0 }, new double[] { 500, 700 }, new double[] { 700, 900 }, new double[] { 800, 1300 }, new double[] { 810, 1400 } })
                {
                    g = g.Then(n => { n.L(Hal).Near = v[0]; n.L(Him).Near = v[1]; });
                    FrontView now = View(g);
                    names.Add(string.Join("+", Step(now, before, both).Where(n => n.Danger).Select(n => About(n, hal) ? "Halbarad" : "Himrion")));
                    before = now;
                }
                Check(string.Join("|", names) == "Halbarad|Himrion||Halbarad|Himrion", "lieutenant.task-told-again: each lord's danger is measured by what was told of him; found " + string.Join(" | ", names));

                // a game I left: what was told there doesn't count in the one I load
                FrontCard card2 = Card();
                FrontWakesUnitReadings.Follow(card2, null);
                Hour big = a.Then(n => n.L(Hal).Near = 5000);
                Step(View(big), View(a), card2);
                Hour loaded = Camped();
                loaded.L(Hal).Near = 200;
                FrontView first = View(loaded);
                Step(first, null, card2);
                w = Step(View(loaded.Then(n => n.L(Hal).Near = 350)), first, card2);
                Check(w.Count == 1 && w[0].Danger, "lieutenant.task-told-again: a danger of 5,000 was told, then I load a save from before it: one of 350 that begins there is told; found " + Told(w));
            }

            /// <summary>
            /// What was told last goes into the save (FrontReading.KeepForSave) and is taken up again by the load (FrontReading.Follow). Reached by name, so that this file is built without them too; then these checks
            /// are noted and not made.
            /// </summary>
            private void ToldOverALoad()
            {
                if (!FrontWakesUnitReadings.There)
                {
                    Note("lieutenant.task-told-again: not checked over a save and a load: there is no FrontReading with KeepForSave and Follow yet");
                    return;
                }
                Hour a = Camped();
                FrontCard mine = Card();
                Lord hal = a.L(Hal);
                void Put(Hour h, double near, double host, double siege = 0)
                {
                    h.L(Hal).Near = near;
                    h.P(Ash).Besieged = siege > 0;
                    h.P(Ash).Besiegers = siege;
                    h.Hosts.Clear();
                    if (host > 0) h.Hosts.Add(new Host { Place = Ash, Strength = host });
                }
                // one game up to a save: each is an hour, the enemies near Halbarad, the host at Ashurz and those who besiege it
                Hour picture = null;   // the hour of the save: the first one after the load is held against it
                JToken SaveAfter(params double[][] hours)
                {
                    FrontWakesUnitReadings.Follow(mine, null);
                    Hour h = a;
                    FrontView last = View(a);
                    foreach (double[] v in hours)
                    {
                        h = h.Then(n => Put(n, v[0], v[1], v[2]));
                        FrontView now = View(h);
                        Step(now, last, mine);
                        last = now;
                    }
                    picture = h;
                    return FrontWakesUnitReadings.Keep(mine);
                }
                bool otherGame = true;
                // another game in between (or straight on), and then the hours after the load: the pieces told in each, "d" a danger of his, "h" a host, "s" the siege as a danger
                string AfterLoad(JToken kept, FrontCard card, Hour saved, params double[][] hours)
                {
                    FrontCard other = Card();
                    FrontWakesUnitShapes.Fill(other, "Name", "another front");
                    FrontWakesUnitShapes.Fill(other, "Goal", "something else");
                    if (otherGame)
                    {
                        FrontWakesUnitReadings.Follow(other, null);
                        Step(View(a.Then(n => Put(n, 90000, 90000))), View(a), other);
                    }
                    FrontWakesUnitReadings.Follow(card, kept);
                    Hour h = saved ?? Camped();
                    FrontView last = View(saved);
                    var told = new List<string>();
                    foreach (double[] v in hours)
                    {
                        h = h.Then(n => Put(n, v[0], v[1], v[2]));
                        FrontView now = View(h);
                        List<FrontNews> got = Step(now, last, card);
                        told.Add((got.Any(n => n.Danger && About(n, hal)) ? "d" : "") + (got.Any(n => n.Kind == "host" && About(n, a.P(Ash))) ? "h" : "")
                                 + (got.Any(n => n.Kind == "siege" && n.Danger && About(n, a.P(Ash))) ? "s" : ""));
                        last = now;
                    }
                    return string.Join(",", told);
                }
                double[] V(double near, double host, double siege = 0) => new[] { near, host, siege };
                JToken save = SaveAfter(V(320, 4000));
                if (save == null || save.Type == JTokenType.Null)
                {
                    Note("lieutenant.task-told-again: not checked over a save and a load: FrontReading.KeepForSave gives nothing after hours read by FrontWakes.Of alone");
                    return;
                }
                string found = AfterLoad(save, mine, picture, V(320, 4000), V(320, 4000), V(500, 6000), V(639, 7999));
                Check(found == ",,,", "lieutenant.task-told-again: a danger and a host were told, then came a save and its load: at the same strength, and up to just under twice, neither is told again; found \"" + found + "\" by hours with " + save?.ToString(Newtonsoft.Json.Formatting.None));
                found = AfterLoad(save, mine, picture, V(320, 4000), V(640, 8000), V(700, 9000));
                Check(found == ",dh,", "lieutenant.task-told-again: grown to twice what was told before the save, both are told again, once; found \"" + found + "\"");
                found = AfterLoad(save, mine, picture, V(640, 8000), V(640, 8000), V(640, 8000));
                Check(found == "dh,,", "lieutenant.task-told-again: also when they have that strength in the first hour after the load; found \"" + found + "\"");
                found = AfterLoad(save, mine, picture, V(320, 4000), V(100, 0), V(320, 4000));
                Check(found == ",h,dh", "lieutenant.task-told-again: over after the load, the host's end is told, and both again when they are back; found \"" + found + "\"");
                save = SaveAfter(V(320, 4000), V(100, 0));
                found = AfterLoad(save, mine, picture, V(100, 0), V(320, 4000));
                Check(found == ",dh", "lieutenant.task-told-again: over before the save and back after the load: told again; found \"" + found + "\"");
                save = SaveAfter(V(320, 4000), V(640, 8000), V(400, 5000));
                found = AfterLoad(save, mine, picture, V(400, 5000), V(900, 9000), V(1279, 15999), V(1280, 16000));
                Check(found == ",,,dh", "lieutenant.task-told-again: what counts is what was told last before the save (640 and 8,000), not the strength at the save; found \"" + found + "\"");

                save = SaveAfter(V(0, 0, 2000), V(0, 0, 1500));
                found = AfterLoad(save, mine, picture, V(0, 0, 1500), V(0, 0, 3999), V(0, 0, 4000));
                Check(found == ",,s", "lieutenant.task-told-again: the siege of a place it holds, told with besiegers of 2,000 before the save: after the load told again at 4,000, not before; found \"" + found + "\"");

                // I load the save after I have played on
                save = SaveAfter(V(320, 4000));
                FrontWakesUnitReadings.Follow(mine, save);
                Hour on = a.Then(n => Put(n, 320, 4000));
                FrontView was = View(on);
                Step(was, null, mine);
                Step(View(on.Then(n => Put(n, 700, 9000))), was, mine);
                otherGame = false;
                found = AfterLoad(save, mine, picture, V(320, 4000), V(640, 8000));
                otherGame = true;
                Check(found == ",dh", "lieutenant.task-told-again: what I was told after that save, in the game I left, doesn't count in the one I load; found \"" + found + "\"");
                save = SaveAfter(V(320, 4000));
                JToken again = null;
                for (int i = 0; i < 5; i++)
                {
                    FrontWakesUnitReadings.Follow(mine, i == 0 ? save : again);
                    again = FrontWakesUnitReadings.Keep(mine);
                }
                found = AfterLoad(again, mine, picture, V(320, 4000), V(639, 7999), V(640, 8000));
                Check(found == ",,dh", "lieutenant.task-told-again: saved and loaded five times without an hour between, it is still the same; found \"" + found + "\"");

                // another card's
                FrontCard another = Card();
                FrontWakesUnitShapes.Fill(another, "Name", "southern front");
                FrontWakesUnitShapes.Fill(another, "Goal", "hold Ashurz");
                FrontWakesUnitShapes.Fill(another, "Hold", new[] { Ash });
                FrontWakesUnitShapes.Fill(another, "Given", 77);
                double[][] slow = { V(400, 5000), V(500, 6000), V(600, 7000), V(700, 8000), V(810, 10100), V(900, 11000) };
                JToken huge = SaveAfter(V(5000, 60000));
                string own = AfterLoad(huge, mine, picture, slow), theirs = AfterLoad(huge, another, null, slow);
                Check(own == ",,,,," && theirs.Contains("d") && theirs.Contains("h"), "lieutenant.task-told-again: what was told of another task isn't taken up: a danger of 5,000 and a host of 60,000 told there keep nothing back here; found \"" + theirs + "\" (with its own card \"" + own + "\")");

                // nothing kept, or something broken
                var bad = new List<string>();
                var broken = new List<JToken> { null, new JObject(), JObject.Parse("{\"told\": 5}"), JObject.Parse("{\"card\": null, \"told\": [1, \"x\", null]}"), JObject.Parse("{\"told\": {\"" + Hal + "\": \"much\", \"" + Ash + "\": {}}}") };
                foreach (JToken with in new JToken[] { JValue.CreateNull(), "much", new JArray(1, 2), new JObject { ["a"] = 1 }, -5, "NaN" })
                {
                    if (!(save.DeepClone() is JObject whole)) break;
                    foreach (JToken leaf in whole.Descendants().OfType<JValue>().ToList()) leaf.Replace(with.DeepClone());
                    broken.Add(whole);
                    foreach (string name in ((JObject)save).Properties().Select(x => x.Name))
                    {
                        var part = (JObject)save.DeepClone();
                        part[name] = with.DeepClone();
                        broken.Add(part);
                    }
                }
                foreach (JToken kept in broken)
                {
                    string text = kept == null ? "null" : kept.ToString(Newtonsoft.Json.Formatting.None);
                    try
                    {
                        string hours = AfterLoad(kept, mine, null, V(100, 0), V(320, 4000), V(400, 5000));
                        if (hours != ",dh," && hours != "h,dh,") bad.Add("\"" + hours + "\" with " + text);
                        FrontWakesUnitReadings.Keep(mine);
                    }
                    catch (Exception e) { bad.Add((e.InnerException ?? e).GetType().Name + " with " + text); }
                }
                Check(bad.Count == 0, "lieutenant.task-told-again: nothing kept, or something that can't be read (" + broken.Count + " cases): it begins anew, a danger and a host that begin then are told, and nothing breaks off" + Found(bad));
                FrontWakesUnitReadings.Follow(mine, null);
            }

            private void NewsSettings()
            {
                Type t = typeof(FrontWakes);
                Value(t, "PullsBack", PullBack, "task-pulls-back");
                Value(t, "Grown", Grown, "task-grown");
                Value(t, "LordFood", 2, "task-food-lord");
                Value(t, "PlaceFood", 3, "task-food-place");
                Hour a = Camped();
                With(() =>
                {
                    Hour c = a.Then(n => { n.L(Hal).Near = 400; n.Hosts.Add(new Host { Place = Ash }); });
                    List<FrontNews> under = New(c.Then(n => { n.L(Hal).Near = 1199; n.Hosts[0].Strength = 11999; }), c), at = New(c.Then(n => { n.L(Hal).Near = 1200; n.Hosts[0].Strength = 12000; }), c);
                    Check(under.Count == 0 && at.Count(n => n.Danger) == 1 && at.Count(n => n.Kind == "host") == 1, "lieutenant.task-grown: set to 3, a danger and a host are told again at three times their strength; found under it " + Told(under) + ", at it " + Told(at));
                }, t, "Grown", 3);
                With(() =>
                {
                    List<FrontNews> five = New(a.Then(n => n.L(Him).FoodDays = 5), a), six = New(a.Then(n => n.L(Him).FoodDays = 6), a);
                    Check(five.Count(n => n.Kind == "food") == 1 && six.Count == 0, "lieutenant.task-food-lord: set to 5, five days of food are told and six aren't; found " + Told(five) + " and " + Told(six));
                }, t, "LordFood", 5);
                Hour shut = a.Then(n => n.P(Thar).Besieged = true);
                With(() =>
                {
                    List<FrontNews> seven = New(shut.Then(n => n.P(Thar).FoodDays = 7), shut), eight = New(shut.Then(n => n.P(Thar).FoodDays = 8), shut);
                    Check(seven.Count(n => n.Kind == "food") == 1 && eight.Count == 0, "lieutenant.task-food-place: set to 7, seven days of food are told and eight aren't; found " + Told(seven) + " and " + Told(eight));
                }, t, "PlaceFood", 7);
            }

            private void TheLimit()
            {
                Hour a = Camped();   // Halbarad has a strength of 400, so his limit is at 300
                Lord hal = a.L(Hal);
                foreach (double near in new double[] { 0, 150, 299 })
                {
                    List<FrontNews> got = New(a.Then(n => n.L(Hal).Near = near), a);
                    Check(got.Count == 0, "lieutenant.task-pulls-back: enemies of " + N(near) + " within a day's march of a lord with 400, limit 0.75: not reached, no news; found " + Told(got));
                }
                foreach (double near in new double[] { 300, 301, 5000 })
                {
                    List<FrontNews> got = New(a.Then(n => n.L(Hal).Near = near), a);
                    Check(got.Count == 1 && got[0].Danger && got[0].Kind == "limit" && About(got[0], hal) && (got[0].Text ?? "").Contains("Halbarad"), "lieutenant.task-danger: enemies of " + N(near) + " have reached the limit of a lord with 400: one danger of the kind limit that names him; found " + Told(got));
                }
                Hour b = a.Then(n => n.L(Hal).Near = 299);
                List<FrontNews> w = New(b.Then(n => n.L(Hal).Near = 300), b);
                Check(w.Count(n => n.Danger) == 1, "lieutenant.task-danger: from 299 to 300: reached now; found " + Told(w));
                Hour c = b.Then(n => n.L(Hal).Near = 320);
                w = New(c.Then(n => n.L(Hal).Near = 325), c);
                Check(w.Count == 0, "lieutenant.task-danger: from 320 to 325 it is the same danger, not a new one; found " + Told(w));
                Hour low = c.Then(n => n.L(Hal).Near = 100);
                w = New(low, c);
                Check(w.All(n => !n.Danger), "lieutenant.task-danger: enemies who go away are no danger; found " + Told(w));
                w = New(low.Then(n => n.L(Hal).Near = 310), low);
                Check(w.Any(n => n.Danger && About(n, hal)), "lieutenant.task-danger: reached again after they had gone: danger again; found " + Told(w));
                w = New(b.Then(n => { n.L(Hal).Strength = 200; n.L(Hal).Men = 200; }), b);
                Check(w.Any(n => n.Danger && About(n, hal)), "lieutenant.task-danger: the limit is a share of his strength: the same enemies reach it when he has lost half his men; found " + Told(w));
                w = New(b.Then(n => { n.L(Hal).Strength = 4000; n.L(Hal).Men = 400; n.L(Hal).Near = 2000; }), b);
                Check(w.Count == 0, "lieutenant.task-pulls-back: of his strength, not of his men: 2,000 against 400 men with a strength of 4,000 isn't it; found " + Told(w));

                // the card says another share
                foreach (KeyValuePair<double, double> kv in new[] { new KeyValuePair<double, double>(0.5, 200), new KeyValuePair<double, double>(1.5, 600), new KeyValuePair<double, double>(3, 1200) })
                {
                    FrontCard card = Card(kv.Key);
                    List<FrontNews> under = New(a.Then(n => n.L(Hal).Near = kv.Value - 1), a, card), at = New(a.Then(n => n.L(Hal).Near = kv.Value), a, card);
                    Check(under.Count == 0 && at.Count(n => n.Danger && About(n, hal)) == 1, "lieutenant.task-pulls-back: a card that says " + N(kv.Key) + ": the limit of a lord with 400 is at " + N(kv.Value) + ", not before; found just under it " + Told(under) + ", at it " + Told(at));
                }

                // a lord who rides alone
                Hour free = Calm(), ring = free.Then(n => n.L(Hal).Near = 5000);
                w = New(ring, free);
                Check(w.Count == 0, "lieutenant.task-danger: a lord who rides by himself, neither in a camp, an army nor a fight, has no limit that rings, however many enemies are near; found " + Told(w));
                w = New(ring.Then(n => { n.L(Hal).Besieging = Nan; n.P(Nan).ByUs = true; }), ring);
                Check(w.Any(n => n.Danger && About(n, hal)), "lieutenant.task-danger: once he lies in a camp, with the same enemies near, it does; found " + Told(w));
                w = New(ring.Then(n => n.L(Hal).InBattle = true), ring);
                Check(w.Any(n => n.Danger && About(n, hal)) && w.Any(n => n.Kind == "battle"), "lieutenant.task-danger: and once he fights, though he began it himself; found " + Told(w));
                w = New(ring.Then(n => n.L(Hal).InArmy = true), ring);
                Check(w.Count(n => n.Danger && About(n, hal)) == 1, "lieutenant.task-danger: and once he marches in an army, once; found " + Told(w));
                Hour army = free.Then(n => n.L(Hal).InArmy = true);
                w = New(army.Then(n => n.L(Hal).Near = 299), army);
                Check(w.Count == 0, "lieutenant.task-danger: in an army, just under his limit: nothing; found " + Told(w));
                w = New(army.Then(n => n.L(Hal).Near = 300), army);
                Check(w.Count == 1 && w[0].Danger && About(w[0], hal), "lieutenant.task-danger: in an army, the limit reached: danger; found " + Told(w));
                w = New(army.Then(n => n.L(Hal).InBattle = n.L(Hal).Attacked = true), army);
                Check(w.Any(n => n.Danger && About(n, hal)), "lieutenant.task-danger: in an army that is attacked: danger; found " + Told(w));

                // one who joins a camp
                Hour lies = Calm();
                lies.P(Nan).ByUs = true;
                lies.L(Hal).Besieging = Nan;
                lies.L(Hal).Near = 700;
                lies.L(Him).Near = 700;
                Hour joined = lies.Then(n => n.L(Him).Besieging = Nan);
                FrontCard camp = Card();
                FrontWakesUnitReadings.Follow(camp, null);
                FrontView v0 = View(lies.Then(n => n.L(Hal).Near = n.L(Him).Near = 0, -1)), v1 = View(lies), v2 = View(joined);
                bool rang = Step(v1, v0, camp).Any(n => n.Danger);
                w = Step(v2, v1, camp);
                Check(rang && w.All(n => !n.Danger), "lieutenant.task-told-again: a lord who joins a camp whose danger was told is no new danger; found " + Told(w));
                Hour stays = joined.Then();
                FrontView v3 = View(stays);
                w = Step(v3, v2, camp);
                Check(w.Count == 0, "lieutenant.task-told-again: nor is he an hour later; found " + Told(w));
                w = Step(View(stays.Then(n => n.L(Hal).Near = n.L(Him).Near = 1400)), v3, camp);
                Check(w.Any(n => n.Danger), "lieutenant.task-told-again: and the danger of that camp is told again when its enemies have doubled; found " + Told(w));
                Hour hit = lies.Then(n => n.L(Hal).InBattle = n.L(Hal).Attacked = true);
                w = New(hit.Then(n => { n.L(Him).Besieging = Nan; n.L(Him).InBattle = n.L(Him).Attacked = true; }), hit);
                Check(w.All(n => !n.Danger), "lieutenant.task-told-again: nor is a lord who joins a camp while it is attacked, when that attack was told; found " + Told(w));
                w = New(lies.Then(n => { n.L(Him).Besieging = Nan; foreach (string id in new[] { Hal, Him }) n.L(id).InBattle = n.L(id).Attacked = true; }), lies);
                Check(w.Any(n => n.Danger && n.Kind == "battle"), "lieutenant.task-danger: if it is attacked in the very hour he joins, that is danger as always, with him in it; found " + Told(w));

                // each lord by himself
                Hour one = a.Then(n => n.L(Hal).Near = 350);
                w = New(one.Then(n => n.L(Him).Near = 650), one);
                Check(w.Count == 1 && w[0].Danger && About(w[0], a.L(Him)), "lieutenant.task-danger: another lord's limit reached while the first one's still is: a new danger, for him alone; found " + Told(w));
                w = New(a.Then(n => n.L(Him).Near = 500), a);
                Check(w.Count == 0, "lieutenant.task-danger: each lord has a limit of his own: 500 isn't that of one with 800; found " + Told(w));
                w = New(one.Then(n => n.L(Hal).InBattle = true), one);
                Check(w.Any(n => n.Kind == "battle" && About(n, hal)), "lieutenant.task-news: a lord past his limit who then fights: the fight is news of its own; found " + Told(w));

                // one who has just got a party again
                Hour gone = Camped();
                Gone(gone.L(Hal), true);
                w = New(gone.Then(n => { Lord l = n.L(Hal); l.Prisoner = false; l.Leads = true; l.Party = PartyOf(Hal); l.Strength = 100; l.Men = 100; l.FoodDays = 12; l.Near = 400; l.Besieging = Nan; }), gone);
                Check(w.Any(n => n.Danger && About(n, hal)), "lieutenant.task-danger: a lord who leads a party again, with four times his strength within a day's march, is in danger from his first hour; found " + Told(w));
            }

            private static Trigger Order(string lord, string text, string kind = "order_ended", string place = null) => new Trigger { Hours = H + 0.5, Kind = kind, Party = PartyOf(lord), Place = place, Text = text };

            private void OrdersOfIt()
            {
                Hour a = Calm(), b = a.Then();
                Lord hal = a.L(Hal);
                var texts = new Dictionary<string, string>
                {
                    ["is done"] = "The order \"Halbarad rests at Tharbad\" ended: he rested there and his ranks are full.",
                    ["failed"] = "The order \"Halbarad besieges Nanduhirion\" ended: the siege of Nanduhirion was broken.",
                    ["didn't begin"] = "Halbarad's next order does not start: he marches in Aragorn's army.",
                    ["was refused"] = "Halbarad's next order was refused: Nanduhirion is no longer an enemy's."
                };
                var said = new List<string>();
                foreach (KeyValuePair<string, string> kv in texts)
                {
                    List<FrontNews> got = New(b, a, null, Order(Hal, kv.Value));
                    Check(got.Count == 1 && got[0].Kind == "order" && !got[0].Danger && About(got[0], hal), "lieutenant.task-news: an order of its lord that " + kv.Key + " is news of the kind order, once, no danger; found " + Told(got));
                    Check(got.Count > 0 && got[0].Hours >= a.At && got[0].Hours <= b.At, "contract 2: its hour is one of these two; found " + (got.Count == 0 ? "nothing" : N(got[0].Hours)));
                    said.AddRange(got.Select(n => n.Text));
                }
                Check(said.Distinct().Count() == 4, "lieutenant.task-news: one that ended because it was done reads otherwise than one that failed, one that didn't begin or one that was refused; found " + string.Join(" | ", said));
                List<FrontNews> d = New(b, a, null, Order(Him, "The order to defend Ashurz ended: he was out of food."));
                Check(d.Count == 1 && d[0].Kind == "order" && About(d[0], a.L(Him)), "contract 2: whose order it was is known by his party's id (Party), also when the game's words don't name him; found " + Told(d));
                d = New(b, a, null, Order(Him, "Decide on the storm of Nanduhirion: a storm begun now would last about 30 hours if nobody came, long enough for every lord of Misty Mountain Orcs to reach it, even from its farthest castle or town, Gundabad, about 26 hours off. The camp holds its storm until you decide.", "tool", Nan));
                Check(d.Count == 1 && d[0].Kind == "decision" && !d[0].Danger && (d[0].Text ?? "").Contains("Nanduhirion"), "lieutenant.task-news: an order that asks for a decision is news of the kind decision, once, with the place; found " + Told(d));
                foreach (string line in new[] { "Halbarad has rested at Tharbad: 400 men, ranks at 100%.", "Halbarad is keeping watch over Ashurz.", "Halbarad can march at full pace again at Tharbad." })
                {
                    d = New(b, a, null, Order(Hal, line, "tool"));
                    Check(d.Count == 0, "lieutenant.task-news: what an order says as it goes on wakes nobody (\"" + line + "\"); found " + Told(d));
                }
                foreach (string kind in new[] { "peace", "quiet_day", "letter", "offer", "check_in" })
                {
                    d = New(b, a, null, new Trigger { Hours = H + 0.5, Kind = kind, Text = "Nothing that has to do with the front (" + kind + ")." });
                    Check(d.Count == 0, "lieutenant.task-news: news of the realm of the kind " + kind + " is none of its news; found " + Told(d));
                }
                d = New(b, a, null, Order(Hal, texts["failed"]), Order(Ing, "The order \"Ingold follows Himrion\" ended: he was beaten."), Order(Hal, texts["didn't begin"]));
                Check(d.Count == 3 && d.Count(n => About(n, hal)) == 2 && d.Any(n => About(n, a.L(Ing))), "lieutenant.news-none-lost: three orders of two lords that ended in one hour are three pieces of news; found " + Told(d));
                d = New(a.Then(n => Gone(n.L(Hal), true)), a, null, Order(Hal, "The order \"Halbarad defends Tharbad\" ended: the lord was taken prisoner."));
                Check(d.Any(n => n.Kind == "lord" && About(n, hal)) && d.Any(n => n.Kind == "order"), "lieutenant.task-news: a lord taken, whose order ended with it: both are told, though his party, which that news names, is there no more; found " + Told(d));
                Trigger[] many = Enumerable.Range(0, 3000).Select(i => i % 1000 == 500 ? Order(Fal, "The order \"Falborn guards Ashurz\" ended: reason " + i + ".") : Order("lord_far_" + i, "The order \"Lord " + i + " guards his castle\" ended: reason " + i + ".")).ToArray();
                d = New(b, a, null, many);
                Check(d.Count == 3 && d.All(n => About(n, a.L(Fal))), "lieutenant.news-none-lost: of 3,000 orders of the realm that ended in one hour the three of its lord are there, and no other; found " + d.Count);
            }

            private void NotItsOwn()
            {
                Hour a = Calm();
                a.Lords.Add(Leads(Other, "Theorin"));
                var changes = new Dictionary<string, Action<Lord>>
                {
                    ["is in a fight"] = l => l.InBattle = l.Attacked = true, ["is past the limit"] = l => { l.Near = 900; l.Besieging = Nan; }, ["is taken"] = l => Gone(l, true), ["is beaten"] = l => Gone(l, false), ["has no food left"] = l => l.FoodDays = 0
                };
                foreach (KeyValuePair<string, Action<Lord>> kv in changes)
                {
                    List<FrontNews> got = New(a.Then(n => kv.Value(n.L(Other))), a);
                    Check(got.Count == 0, "lieutenant.task-news: a lord who isn't on its card " + kv.Key + ": none of its news; found " + Told(got));
                }
                List<FrontNews> d = New(a.Then(), a, null, Order(Other, "The order \"Theorin defends Pelargir\" ended: he was beaten."), Order(Other, "Decide on the storm of Moria: Theorin's camp holds its storm until you decide.", "tool"));
                Check(d.Count == 0, "lieutenant.task-news: nor are his orders and what they ask; found " + Told(d));
                d = New(a.Then(), a, null, new Trigger { Hours = H + 1, Kind = "besieged", Place = "town_far", Party = "party_far", Text = "Pelargir is besieged by Angamaite (Umbar), 2,400 men." },
                        new Trigger { Hours = H + 1, Kind = "holding_changed", Place = "castle_far", Text = "Calembel passed from Kingdom of Arnor and Gondor to Umbar." });
                Check(d.Count == 0, "lieutenant.task-area: a siege of a town and the loss of a castle that are neither on its card nor in the view of its area are none; found " + Told(d));
            }

            private void FirstLook()
            {
                Hour calm = Calm(), full = Calm();
                full.L(Hal).InBattle = true;
                full.L(Ing).Near = 900;
                full.L(Ing).Besieging = Nan;
                full.P(Thar).Besieged = true;
                full.P(Nan).ByUs = true;
                full.Hosts.Add(new Host { Place = Ash });
                List<FrontNews> got = New(calm, null);
                Check(got.All(n => !n.Danger), "lieutenant.task-news: the first hour of a task, with no hour before it, on a calm front: no danger; found " + Told(got));
                got = New(full, null);
                Check(got.All(n => !string.IsNullOrWhiteSpace(n.Text)), "contract 2: the first hour of a task in the middle of a war can be read; found " + Told(got));
                Note("lieutenant.task-news: what stands in the first hour, with none before it: " + Told(got));
                got = New(calm, null, null, Order(Hal, "The order \"Halbarad defends Tharbad\" ended: he was beaten."));
                Check(got.Any(n => n.Kind == "order" && About(n, calm.L(Hal))), "lieutenant.task-news: an order that ended in that first hour is news, whatever stood before; found " + Told(got));

                // a lord who is only in one of the two
                Hour less = Calm();
                less.Lords.RemoveAll(l => l.Id == Hal);
                got = New(calm.Then(n => n.L(Ing).InBattle = true), less);
                Check(got.Any(n => n.Kind == "battle" && About(n, calm.L(Ing))) && got.All(n => !n.Danger || !About(n, calm.L(Hal))), "contract 2: a lord who wasn't in the hour before is no danger by himself, and the others' news is told; found " + Told(got));
                got = New(less.Then(n => n.L(Ing).InBattle = true), calm);
                Check(got.Any(n => n.Kind == "battle" && About(n, calm.L(Ing))), "contract 2: a lord who is missing now doesn't keep the others' news back; found " + Told(got));
                Note("lieutenant.task-news: a lord of the card who is in the view no longer: " + Told(got.Where(n => About(n, calm.L(Hal))).ToList()));
                Hour danger = Calm();
                danger.L(Hal).Near = 900;
                danger.L(Hal).Besieging = Nan;
                got = New(danger.Then(), less);
                Check(got.Any(n => n.Danger && About(n, calm.L(Hal))), "lieutenant.task-danger: a lord who is new in the view and past his limit is a danger; found " + Told(got));

                // a place only in one of the two
                Hour noPlace = Calm();
                noPlace.Places.RemoveAll(p => p.Id == Thar);
                got = New(calm.Then(n => n.P(Ash).Besieged = true), noPlace);
                Check(got.Any(n => n.Danger && About(n, calm.P(Ash))), "contract 2: a place that wasn't in the hour before doesn't keep the others' news back; found " + Told(got));
                got = New(noPlace.Then(n => n.P(Ash).Besieged = true), calm);
                Check(got.Any(n => n.Danger && About(n, calm.P(Ash))), "contract 2: nor one that is missing now; found " + Told(got));
                got = New(calm.Then(n => n.P(Thar).Besieged = true), noPlace);
                Check(got.Any(n => n.Danger && About(n, calm.P(Thar))), "lieutenant.task-danger: a place it holds that is new in the view and besieged is a danger; found " + Told(got));
            }

            private void ManyAtOnce()
            {
                Hour a = Calm();
                Hour b = a.Then(n =>
                {
                    n.L(Hal).InBattle = true;
                    n.L(Ing).InBattle = true;
                    n.L(Him).Near = 700;
                    n.L(Him).Besieging = Nan;
                    Gone(n.L(Fal), true);
                    n.P(Thar).Besieged = true;
                    n.P(Ash).Besieged = true;
                    n.P(Nan).ByUs = true;
                    n.P(Vil).Ours = false;
                    n.Hosts.Add(new Host { Place = Nan });
                }, 45);
                List<FrontNews> got = New(b, a, null, Order(Fal, "The order \"Falborn guards Ashurz\" ended: he was beaten."));
                var bad = new List<string>();
                foreach (string id in new[] { Hal, Ing }) if (!got.Any(n => n.Kind == "battle" && About(n, a.L(id)))) bad.Add("no fight of " + a.L(id).Name);
                if (!got.Any(n => n.Danger && About(n, a.L(Him)))) bad.Add("no danger for Himrion");
                if (!got.Any(n => n.Kind == "lord" && About(n, a.L(Fal)))) bad.Add("Falborn's capture isn't told");
                if (!got.Any(n => n.Kind == "order" && About(n, a.L(Fal)))) bad.Add("Falborn's order isn't told");
                foreach (string id in new[] { Thar, Ash }) if (!got.Any(n => n.Danger && n.Kind == "siege" && About(n, a.P(id)))) bad.Add("no danger at " + a.P(id).Name);
                foreach (string id in new[] { Nan, Vil }) if (!got.Any(n => (n.Kind == "siege" || n.Kind == "place") && About(n, a.P(id)))) bad.Add("nothing on " + a.P(id).Name);
                if (!got.Any(n => n.Kind == "host" && About(n, a.P(Nan)))) bad.Add("no host at Nanduhirion");
                Check(bad.Count == 0, "lieutenant.task-news: ten things that happen in one gap are all told" + Found(bad) + (bad.Count == 0 ? "" : "; found " + Told(got)));
                var known = new HashSet<string> { "battle", "siege", "place", "host", "lord", "food", "order", "decision", "limit", "quiet" };
                Check(got.All(n => known.Contains(n.Kind ?? "")), "contract 2: each has one of the ten kinds; found " + string.Join(", ", got.Select(n => n.Kind).Distinct()));
            }

            // ---------- hours by chance ----------

            private static bool Past(Lord l) => l.Leads && (l.Besieging != null || l.InBattle || l.InArmy) && l.Near >= PullBack * l.Strength;
            private static bool Hungry(Place p) => p.Ours && p.Besieged && p.FoodDays <= 3;

            /// <summary>The next hour by chance. Strengths are multiples of four, so that three quarters of them are exact.</summary>
            private static Hour Chance(Hour h, Random rnd, int one, double gap)
            {
                bool Now() => rnd.Next(one) == 0;
                return h.Then(n =>
                {
                    foreach (Lord l in n.Lords)
                    {
                        if (!l.Leads)
                        {
                            if (!l.Prisoner && Now()) l.Prisoner = true;
                            else if (Now()) { l.Prisoner = false; l.Leads = true; l.Party = PartyOf(l.Id) + "_" + rnd.Next(1000); l.Men = 100; l.Strength = 4 * rnd.Next(20, 60); l.FoodDays = 12; l.Near = 0; }
                        }
                        else if (Now()) Gone(l, rnd.Next(3) > 0);
                        if (!l.Leads) continue;
                        if (Now()) { l.InBattle = !l.InBattle; l.Attacked = l.InBattle && rnd.Next(2) == 0; }
                        else if (l.InBattle && Now()) l.Attacked = !l.Attacked;   // out of one fight and into another within the hour
                        if (Now()) l.InArmy = !l.InArmy;
                        if (Now()) l.Strength = 4 * rnd.Next(20, 300);
                        if (rnd.Next(3) == 0) l.Near = Math.Max(0, l.Strength * new[] { 0, 0.25, 0.5, 0.75, 0.75, 1, 1.5, 2, 3 }[rnd.Next(9)] + (rnd.Next(3) - 1));
                        if (Now()) l.FoodDays = rnd.Next(2) == 0 ? rnd.Next(0, 3) : rnd.Next(3, 40);
                    }
                    foreach (Place p in n.Places)
                    {
                        if (Now()) { p.Ours = !p.Ours; p.Besieged = p.ByUs = false; }
                        else if (Now()) { if (p.Besieged || p.ByUs) p.Besieged = p.ByUs = false; else if (p.Ours) p.Besieged = true; else p.ByUs = true; }
                        p.Besiegers = !p.Besieged && !p.ByUs ? 0 : p.Besiegers <= 0 ? rnd.Next(500, 5000) : rnd.Next(4) > 0 ? p.Besiegers : Math.Max(100, Math.Round(p.Besiegers * (0.4 + 1.3 * rnd.NextDouble())));
                        if (Now()) p.FoodDays = rnd.Next(2) == 0 ? rnd.Next(0, 4) : rnd.Next(4, 60);
                    }
                    // who lies in one of our camps
                    List<string> camps = n.Places.Where(p => p.ByUs).Select(p => p.Id).ToList();
                    foreach (Lord l in n.Lords)
                    {
                        CampOf.TryGetValue(l.Id, out string his);
                        if (!l.Leads || his == null || !camps.Contains(his)) l.Besieging = null;
                        else if (l.Besieging == null ? rnd.Next(3) == 0 : Now()) l.Besieging = l.Besieging == null ? his : null;
                    }
                    foreach (string id in new[] { Thar, Ash, Nan, Near })
                        if (Now()) { if (n.Hosts.RemoveAll(x => x.Place == id) == 0) n.Hosts.Add(new Host { Place = id, Lords = new Host().Lords.Select(x => x + " of " + id).ToArray(), Men = rnd.Next(1200, 6000), Strength = rnd.Next(3000, 9000) }); }
                    foreach (Host x in n.Hosts) { x.Men += rnd.Next(-9, 10); x.Strength = rnd.Next(5) == 0 ? Math.Max(2000, Math.Round(x.Strength * (0.5 + rnd.NextDouble()))) : x.Strength + rnd.Next(-9, 10); }
                }, gap);
            }

            /// <summary>
            /// What an hour has to bring by the entries, and what it brings beyond or wrongly. told: with what strength each lord's limit and each host was told last. Less than nothing: another danger of that lord was
            /// told since (he was attacked), so that "last told" can be read in two ways, and either is taken.
            /// </summary>
            private static void Judge(Hour before, Hour now, List<Trigger> triggers, List<FrontNews> got, Dictionary<string, double> told, List<string> lacks, List<string> toomuch, List<string> danger)
            {
                string at = "hour " + N(now.At) + ": ";
                var card = new HashSet<string> { Hal, Ing, Him, Fal };
                var hold = new HashSet<string> { Thar, Ash };
                foreach (Lord l in now.Lords.Where(l => card.Contains(l.Id)))
                {
                    Lord o = before.L(l.Id);
                    List<FrontNews> his = got.Where(n => About(n, l)).ToList();
                    if (l.InBattle && !o.InBattle && !his.Any(n => n.Kind == "battle")) lacks.Add(at + "the fight of " + l.Name + " isn't told");
                    if (!l.InBattle && o.InBattle && l.Leads && !his.Any(n => n.Kind == "battle")) lacks.Add(at + "the end of the fight of " + l.Name + " isn't told");
                    if (l.Attacked && !o.Attacked && !his.Any(n => n.Danger)) lacks.Add(at + l.Name + " is attacked: no danger");
                    if ((l.Prisoner && !o.Prisoner || !l.Leads && o.Leads) && !his.Any(n => n.Kind == "lord")) lacks.Add(at + l.Name + " taken or beaten, not told");
                    if (l.Leads && o.Leads && l.FoodDays <= 2 && o.FoodDays > 2 && !his.Any(n => n.Kind == "food")) lacks.Add(at + "the food of " + l.Name + " isn't told");
                    foreach (string kind in new[] { "battle", "food", "limit" }) if (got.Count(n => n.Kind == kind && His(n, l)) > 1) toomuch.Add(at + kind + " of " + l.Name + " told " + got.Count(n => n.Kind == kind && His(n, l)) + " times");
                    bool known = told.TryGetValue(l.Id, out double with), tells = got.Any(n => n.Kind == "limit" && n.Danger && His(n, l));
                    string line = at + "the limit of " + l.Name + " (" + N(l.Near) + " against " + N(l.Strength) + (known ? ", told last with " + N(with) : ", new") + ")";
                    if (!Past(l)) told.Remove(l.Id);
                    else if (!known || with > 0 && l.Near >= Grown * with)
                    {
                        if (!his.Any(n => n.Danger)) lacks.Add(line + ": no danger");
                        told[l.Id] = l.Near;
                    }
                    else
                    {
                        if (with > 0 && tells) toomuch.Add(line + ": told again");
                        if (tells) told[l.Id] = l.Near;
                        else if (his.Any(n => n.Danger)) told[l.Id] = -1;
                    }
                }
                foreach (Place p in now.Places)
                {
                    Place o = before.P(p.Id);
                    List<FrontNews> its = got.Where(n => (n.Kind == "siege" || n.Kind == "place") && About(n, p)).ToList();
                    bool was = o.Besieged || o.ByUs, isNow = p.Besieged || p.ByUs;
                    if (isNow && !was && !its.Any(n => n.Kind == "siege" && (n.Danger || !hold.Contains(p.Id) || !p.Besieged))) lacks.Add(at + "the siege of " + p.Name + (hold.Contains(p.Id) ? ", held," : "") + ": " + Told(its));
                    if ((was != isNow || p.Ours != o.Ours) && its.Count == 0) lacks.Add(at + "nothing on " + p.Name);
                    string siege = "siege " + p.Id;
                    bool theirs = hold.Contains(p.Id) && p.Besieged, rings = its.Any(n => n.Kind == "siege" && n.Danger), known = told.TryGetValue(siege, out double with);
                    if (!theirs) told.Remove(siege);
                    else if (rings != (!known || p.Besiegers >= Grown * with)) (rings ? toomuch : lacks).Add(at + "the siege of " + p.Name + ", held, besiegers " + N(p.Besiegers) + (known ? ", told last with " + N(with) : ", new") + ": " + (rings ? "told as danger" : "no danger"));
                    if (theirs && (rings || !known || p.Besiegers >= Grown * with)) told[siege] = p.Besiegers;
                    int food = got.Count(n => n.Kind == "food" && n.Lord == null && About(n, p));
                    if (Hungry(p) && !Hungry(o) && food == 0) lacks.Add(at + "the food of " + p.Name + " (" + N(p.FoodDays) + " days, besieged) isn't told");
                    if (food > 1) toomuch.Add(at + "the food of " + p.Name + " told " + food + " times");
                }
                foreach (string id in now.Places.Select(p => p.Id))
                {
                    Host x = now.Hosts.FirstOrDefault(h => h.Place == id);
                    int times = got.Count(n => n.Kind == "host" && About(n, now.P(id)));
                    bool known = told.TryGetValue(id, out double with), due = x == null ? known : !known || x.Strength >= Grown * with;
                    if ((times > 0) != due || times > 1) (due && times == 0 ? lacks : toomuch).Add(at + "the host at " + id + " (" + (x == null ? "gone" : "strength " + N(x.Strength)) + (known ? ", told last with " + N(with) : ", new") + ") told " + times + " times");
                    if (x == null) told.Remove(id);
                    else if (due) told[id] = x.Strength;
                }
                Lord Whose(Trigger t) => now.Lords.FirstOrDefault(l => l.Party == t.Party) ?? now.L(before.Lords.First(l => l.Party == t.Party).Id);
                foreach (Trigger t in triggers.Where(t => card.Contains(Whose(t).Id)))
                {
                    bool decision = t.Text.StartsWith("Decide on");
                    if (t.Kind == "tool" && !decision) continue;
                    if (!got.Any(n => n.Kind == (decision ? "decision" : "order") && About(n, Whose(t)))) lacks.Add(at + "not told: " + t.Text);
                }

                foreach (FrontNews n in got)
                {
                    Lord l = now.Lords.FirstOrDefault(x => His(n, x)) ?? now.Lords.FirstOrDefault(x => n.Place == null && About(n, x));
                    Place p = now.Places.FirstOrDefault(x => n.Place == x.Id || n.Place == x.Name) ?? now.Places.FirstOrDefault(x => About(n, x));
                    Lord lo = l == null ? null : before.L(l.Id);
                    Place po = p == null ? null : before.P(p.Id);
                    bool theirs = l != null && !card.Contains(l.Id), changed;
                    switch (n.Kind)
                    {
                        case "battle": changed = l != null && (l.InBattle != lo.InBattle || l.Attacked != lo.Attacked); break;
                        case "lord": changed = l != null && (l.Prisoner != lo.Prisoner || l.Leads != lo.Leads); break;
                        case "food": changed = l != null ? l.FoodDays <= 2 && (lo.FoodDays > 2 || !lo.Leads) : p != null && Hungry(p) && !Hungry(po); break;
                        case "limit": changed = l != null && (Past(l) || Past(lo)); break;   // whether it was due is looked at above
                        case "siege": case "place": changed = p != null && (hold.Contains(p.Id) && p.Besieged && n.Danger || p.Besieged != po.Besieged || p.ByUs != po.ByUs || p.Ours != po.Ours); break;
                        case "host": changed = p != null; break;   // looked at above
                        case "order": case "decision": changed = triggers.Any(t => l != null && Whose(t) == l && (t.Kind == "order_ended" || t.Text.StartsWith("Decide on"))); break;
                        default: changed = false; break;
                    }
                    if (theirs || !changed) toomuch.Add(at + n.Kind + " \"" + n.Text + "\" though " + (theirs ? "he isn't on the card" : "nothing changed there"));
                    if (n.Hours < before.At || n.Hours > now.At) toomuch.Add(at + "news of hour " + N(n.Hours));
                    bool may = n.Kind == "battle" && l != null && (l.Attacked || l.InBattle && Past(l)) || n.Kind == "limit" && l != null && Past(l) || n.Kind == "siege" && p != null && hold.Contains(p.Id) && p.Besieged;
                    if (n.Danger && !may) danger.Add(at + n.Kind + " \"" + n.Text + "\"");
                }
                foreach (IGrouping<string, FrontNews> g in got.GroupBy(n => n.Kind + "|" + n.Lord + "|" + n.Place + "|" + n.Text))
                    if (g.Count() > 1) toomuch.Add(at + g.Count() + " times " + g.Key);
            }

            private static List<Trigger> Endings(Hour now, Hour before, Random rnd, ref int made)
            {
                var list = new List<Trigger>();
                foreach (Lord l in now.Lords)
                {
                    string party = l.Party ?? before.L(l.Id).Party;   // an order that ended with his party still names it
                    if (rnd.Next(14) != 0 || party == null) continue;
                    int k = rnd.Next(3);
                    string text = k == 0 ? "The order \"" + l.Name + " goes on guard\" ended: reason " + ++made + "." : k == 1 ? "Decide on the storm of the hill fort: " + l.Name + "'s camp holds its storm until you decide, case " + ++made + "." : l.Name + " has rested " + ++made + " times: ranks at 90%.";
                    list.Add(new Trigger { Hours = before.At + (now.At - before.At) / 2, Kind = k == 0 ? "order_ended" : "tool", Party = party, Text = text });
                }
                return list;
            }

            private static Hour Front()
            {
                Hour h = Camped();
                h.Lords.Add(Leads(Other, "Theorin"));
                h.Lords.Add(Leads("lord_galenor", "Galenor"));
                return h;
            }

            private void HoursByChance()
            {
                var rnd = new Random(45);
                List<string> lacks = new List<string>(), toomuch = new List<string>(), danger = new List<string>();
                int hours = 0, pieces = 0, made = 0, dangers = 0, loads = 0;
                for (int run = 0; run < 60; run++)
                {
                    FrontCard card = Card();
                    FrontWakesUnitReadings.Follow(card, null);
                    Hour h = Front();
                    FrontView last = View(h);
                    var told = new Dictionary<string, double>();
                    int one = new[] { 4, 9, 25 }[run % 3];
                    for (int i = 0; i < 60; i++)
                    {
                        if (FrontWakesUnitReadings.There && rnd.Next(10) == 0)   // saved and loaded: what was told last stays what it was
                        {
                            JToken kept = FrontWakesUnitReadings.Keep(card);
                            FrontWakesUnitReadings.Follow(Card(1.25), null);
                            card = Card();
                            FrontWakesUnitReadings.Follow(card, kept);
                            last = View(h);
                            loads++;
                        }
                        Hour n = Chance(h, rnd, one, rnd.Next(12) == 0 ? rnd.Next(2, 46) : 1);
                        List<Trigger> triggers = Endings(n, h, rnd, ref made);
                        FrontView now = View(n);
                        List<FrontNews> got = Step(now, last, card, triggers.ToArray());
                        last = now;
                        Judge(h, n, triggers, got, told, lacks, toomuch, danger);
                        hours++;
                        pieces += got.Count;
                        dangers += got.Count(x => x.Danger);
                        h = n;
                    }
                }
                string of = "over " + hours + " hours by chance on 60 fronts with " + loads + " loads (" + pieces + " pieces of news, " + dangers + " of them danger) ";
                Check(lacks.Count == 0, "lieutenant.task-news, .task-danger: " + of + "every fight, siege, loss, host, lord taken or beaten, limit, hunger, order and question of the card is told, and what has doubled since it was told last" + Found(lacks));
                Check(toomuch.Count == 0, "lieutenant.task-news: " + of + "nothing is told of lords who aren't on the card, nothing twice or without a change, no danger or host again that hasn't doubled" + Found(toomuch));
                Check(danger.Count == 0, "lieutenant.task-danger: " + of + "nothing is called danger but a fight the enemy began, a limit that is reached and a siege of a place it holds" + Found(danger));
            }

            /// <summary>From the two hours to the look: what FrontWakes finds goes into the clock, and nothing of it is lost on the way.</summary>
            private void WholeWay()
            {
                var rnd = new Random(33);
                List<string> bad = new List<string>(), late = new List<string>();
                int looks = 0, hours = 0, made = 0, dangers = 0;
                for (int run = 0; run < 12; run++)
                {
                    FrontCard card = Card();
                    FrontWakesUnitReadings.Follow(card, null);
                    var c = new FrontClock();
                    Hour h = Front();
                    FrontView before = View(h);
                    DateTime real = R.AddMinutes(rnd.Next(0, 600));
                    Look(c, h.At, real);
                    double last = h.At;
                    var pending = new List<FrontNews>();
                    for (int i = 0; i < 400; i++)
                    {
                        Hour n = Chance(h, rnd, 60, rnd.Next(60) == 0 ? 45 : 1);
                        real = real.AddSeconds(rnd.Next(60, 130));
                        FrontView now = View(n);
                        List<FrontNews> got = Step(now, before, card, Endings(n, h, rnd, ref made).ToArray());
                        before = now;
                        foreach (FrontNews x in got)
                        {
                            x.Text += " #" + ++made + "#";
                            pending.Add(x);
                            c.Add(x);
                        }
                        dangers += got.Count(x => x.Danger);
                        hours++;
                        h = n;
                        if (c.Left(real) <= Kept) real = Pass(c, real, real.AddHours(3));   // I play on later: the answers are not what this is about
                        bool want = pending.Any(x => x.Danger) || h.At - last >= Quiet || pending.Count > 0 && h.At - last >= Gathers, due = c.Due(h.At, real) != null;
                        if (want != due) late.Add("front " + run + ", hour " + N(h.At) + ": " + (due ? "due" : "not due") + " " + N(h.At - last) + " hours after the last look, " + pending.Count + " pieces, " + pending.Count(x => x.Danger) + " of them danger");
                        if (!due) continue;
                        looks++;
                        string wrong = Wrong(Look(c, h.At, real), pending);
                        if (wrong != null) bad.Add("front " + run + ", hour " + N(h.At) + ": " + wrong);
                        pending.Clear();
                        last = h.At;
                    }
                }
                Check(late.Count == 0, "lieutenant.task-when: twelve fronts of 400 hours each, from what happens to the look: danger the same hour, other news after " + Gathers + " hours, a quiet front after " + Quiet + " (" + looks + " looks, " + dangers + " dangers)" + Found(late));
                Check(bad.Count == 0, "lieutenant.news-none-lost: and all that happened in these " + hours + " hours stands in one look, and in one only" + Found(bad));
            }

            /// <summary>FrontPace speaks of the game's own modes, so its checks run in a domain that finds the game's DLLs.</summary>
            private void ThePace()
            {
                AppDomain own = AppDomain.CreateDomain("a front slows the game down", null, AppDomain.CurrentDomain.SetupInformation);
                try
                {
                    var bench = (FrontPaceUnitBench)own.CreateInstanceAndUnwrap(typeof(FrontPaceUnitBench).Assembly.FullName, typeof(FrontPaceUnitBench).FullName);
                    foreach (string line in bench.Run())
                        if (line[0] == ' ') Note(line.Substring(1));
                        else Check(line[0] == '+', line.Substring(1));
                }
                finally { AppDomain.Unload(own); }
            }
        }
    }

    /// <summary>
    /// Fills the shapes of the contract handed-over by the names it gives. It names what a card and a view hold, not whether a row is found by its id or carries it, nor the types: a list or an array, a number of
    /// lords or their names, "besieging" as a yes or as the place. Each of these is taken; only a name that is missing isn't.
    /// </summary>
    internal static class FrontWakesUnitShapes
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.IgnoreCase;

        private static Type TypeOf(object o, string name, out Action<object> set, out Func<object> get)
        {
            FieldInfo f = o.GetType().GetField(name, Any);
            if (f != null)
            {
                set = v => f.SetValue(o, v);
                get = () => f.GetValue(o);
                return f.FieldType;
            }
            PropertyInfo p = o.GetType().GetProperty(name, Any);
            if (p != null)
            {
                set = p.GetSetMethod(true) == null ? (Action<object>)null : v => p.SetValue(o, v);
                get = () => p.GetValue(o);
                return p.PropertyType;
            }
            set = null;
            get = null;
            return null;
        }

        /// <summary>Sets one field by its name; false when there is none and none must be.</summary>
        public static bool Fill(object o, string name, object value, bool must = true)
        {
            Type t = TypeOf(o, name, out Action<object> set, out Func<object> get);
            if (t == null)
            {
                if (must) throw new InvalidOperationException("contract handed-over: " + o.GetType().Name + " has no " + name);
                return false;
            }
            Type plain = Nullable.GetUnderlyingType(t) ?? t;
            if (value == null && plain != t)
            {
                if (set == null) throw new InvalidOperationException("contract handed-over: " + o.GetType().Name + "." + name + " can't be set");
                set(null);
                return true;
            }
            if (value is string[] many)
            {
                if (plain == typeof(string)) value = string.Join(", ", many);
                else if (plain.IsPrimitive) value = Convert.ChangeType(many.Length, plain, CultureInfo.InvariantCulture);
                else if (plain.IsArray) value = many;
                else if (get() is ICollection<string> there && !there.IsReadOnly)
                {
                    there.Clear();
                    foreach (string s in many) there.Add(s);
                    return true;
                }
                else value = plain.IsAssignableFrom(typeof(List<string>)) ? (object)many.ToList() : new HashSet<string>(many);
            }
            else if (plain == typeof(bool) && !(value is bool)) value = value != null;
            else if (plain == typeof(string) && value is bool yes) value = yes ? "yes" : null;
            else if (value != null && plain.IsPrimitive) value = Convert.ChangeType(value, plain, CultureInfo.InvariantCulture);
            if (set == null) throw new InvalidOperationException("contract handed-over: " + o.GetType().Name + "." + name + " can't be set");
            set(value);
            return true;
        }

        /// <summary>The rows of a view: each its id (null: it has none) and its names and values one after the other; a name with a question mark before it is beyond the contract and may be missing.</summary>
        public static void Rows(object view, string name, IEnumerable<KeyValuePair<string, object[]>> rows)
        {
            Type t = TypeOf(view, name, out Action<object> set, out Func<object> get);
            if (t == null) throw new InvalidOperationException("contract handed-over: " + view.GetType().Name + " has no " + name);
            Type[] parts = t.IsArray ? new[] { t.GetElementType() } : t.GetGenericArguments();
            Type row = parts.Last();
            var made = new List<KeyValuePair<string, object>>();
            foreach (KeyValuePair<string, object[]> r in rows)
            {
                object o = Activator.CreateInstance(row, true);
                if (r.Key != null) Fill(o, "Id", r.Key, parts.Length == 1);
                for (int i = 0; i < r.Value.Length; i += 2)
                {
                    var field = (string)r.Value[i];
                    Fill(o, field.TrimStart('?'), r.Value[i + 1], field[0] != '?');
                }
                made.Add(new KeyValuePair<string, object>(r.Key ?? "row_" + made.Count, o));
            }
            if (t.IsArray)
            {
                Array a = Array.CreateInstance(row, made.Count);
                for (int i = 0; i < made.Count; i++) a.SetValue(made[i].Value, i);
                set(a);
                return;
            }
            object all = get();
            bool byId = parts.Length == 2;
            if (all == null || !(byId ? all is IDictionary : all is IList && !(all is Array)))
            {
                all = Activator.CreateInstance((byId ? typeof(Dictionary<,>) : typeof(List<>)).MakeGenericType(parts));
                if (set == null) throw new InvalidOperationException("contract handed-over: " + view.GetType().Name + "." + name + " can't be set");
                set(all);
            }
            foreach (KeyValuePair<string, object> r in made)
                if (byId) ((IDictionary)all)[r.Key] = r.Value;
                else ((IList)all).Add(r.Value);
        }

        private const BindingFlags Still = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        /// <summary>A setting by the name the contract gives it, as a number (a switch: 1 or 0).</summary>
        public static double Setting(Type type, string name)
        {
            FieldInfo f = type.GetField(name, Still);
            PropertyInfo p = type.GetProperty(name, Still);
            if (f == null && p == null) throw new InvalidOperationException("contract handed-over: " + type.Name + " has no static " + name);
            object v = f != null ? f.IsLiteral ? f.GetRawConstantValue() : f.GetValue(null) : p.GetValue(null);
            return v is bool b ? b ? 1 : 0 : Convert.ToDouble(v, CultureInfo.InvariantCulture);
        }

        /// <summary>Sets it; false when it is a constant.</summary>
        public static bool Set(Type type, string name, double value)
        {
            FieldInfo f = type.GetField(name, Still);
            PropertyInfo p = type.GetProperty(name, Still);
            if (f != null ? f.IsLiteral || f.IsInitOnly : p == null || p.GetSetMethod(true) == null) return false;
            Type kind = f?.FieldType ?? p.PropertyType;
            object v = kind == typeof(bool) ? value != 0 : Convert.ChangeType(value, kind, CultureInfo.InvariantCulture);
            if (f != null) f.SetValue(null, v);
            else p.SetValue(null, v);
            return true;
        }
    }

    /// <summary>What was told last, in the save and out of it: FrontReading by its name, whether it is one for all or an object for each task.</summary>
    internal static class FrontWakesUnitReadings
    {
        private const BindingFlags All = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private static readonly Type It = typeof(FrontWakes).Assembly.GetType("BannerlordAgents.FrontReading");
        private static readonly MethodInfo KeepForSave = It?.GetMethods(All).FirstOrDefault(m => m.Name == "KeepForSave"), Follows = It?.GetMethods(All).FirstOrDefault(m => m.Name == "Follow");
        private static object _now;

        public static bool There => KeepForSave != null && Follows != null;

        private static object Call(MethodInfo m, FrontCard card, JToken kept)
        {
            if (!m.IsStatic && _now == null) _now = Activator.CreateInstance(It, true);
            object[] args = m.GetParameters().Select(x => x.ParameterType == typeof(FrontCard) ? card : x.ParameterType == typeof(string) ? kept?.ToString() : x.ParameterType.IsAssignableFrom(typeof(JObject)) || x.ParameterType == typeof(JObject) ? kept
                                                          : x.HasDefaultValue ? x.DefaultValue : x.ParameterType.IsValueType ? Activator.CreateInstance(x.ParameterType) : null).ToArray();
            return m.Invoke(m.IsStatic ? null : _now, args);
        }

        /// <summary>A task begins, or a save is loaded: from here on this card's front is read, with what was kept of it (null: nothing).</summary>
        public static void Follow(FrontCard card, JToken kept)
        {
            if (!There) return;
            object got = Call(Follows, card, kept);
            if (got != null && It.IsInstanceOfType(got)) _now = got;
        }

        /// <summary>What the save keeps, through text and back, as a save has it.</summary>
        public static JToken Keep(FrontCard card)
        {
            object got = Call(KeepForSave, card, null);
            return got == null ? null : JToken.Parse(got is string text ? text : ((JToken)got).ToString());
        }
    }

    /// <summary>The game slows down for a danger: FrontPace on the game's own modes, in a domain that has its DLLs. Each line it returns is a check ("+" or "-", then its words) or a note (" ").</summary>
    internal sealed class FrontPaceUnitBench : MarshalByRefObject
    {
        public override object InitializeLifetimeService() => null;

        public string[] Run()
        {
            InstalledGame.Find();
            return Checks();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string[] Checks() => new FrontPaceUnitChecks().All();
    }

    /// <summary>The checks of FrontPace themselves; made only once the domain finds the game's DLLs.</summary>
    internal sealed class FrontPaceUnitChecks
    {
        private readonly List<string> _lines = new List<string>();

        private static readonly CampaignTimeControlMode[] Modes = (CampaignTimeControlMode[])Enum.GetValues(typeof(CampaignTimeControlMode));
        private static readonly CampaignTimeControlMode[] Fast = Modes.Where(IsFast).ToArray(), Still = Modes.Where(IsStill).ToArray(), Normal = Modes.Where(IsNormal).ToArray();

        private static bool IsStill(CampaignTimeControlMode m) => m == CampaignTimeControlMode.Stop || m == CampaignTimeControlMode.FastForwardStop;
        private static bool IsNormal(CampaignTimeControlMode m) => m == CampaignTimeControlMode.StoppablePlay || m == CampaignTimeControlMode.UnstoppablePlay;
        private static bool IsFast(CampaignTimeControlMode m) => !IsStill(m) && !IsNormal(m);

        /// <summary>
        /// The speed I had, given back: the very mode. Only where I pressed play myself between the danger and its answer, or came back from a pause, may it be the fast mode I can stop instead (StoppableFastForward).
        /// </summary>
        private static bool Back(CampaignTimeControlMode now, CampaignTimeControlMode had, bool touched) => now == had || touched && now == CampaignTimeControlMode.StoppableFastForward;

        private void Check(bool ok, string what) => _lines.Add((ok ? "+" : "-") + what);
        private void Note(string what) => _lines.Add(" " + what);
        private static string Found(List<string> bad) => bad.Count == 0 ? "" : " (" + bad.Count + " times not; " + string.Join(" | ", bad.Take(3)) + ")";

        /// <summary>The game: its mode, and what FrontPace remembers. A frame asks FrontPace and does what it says.</summary>
        private sealed class Game
        {
            public CampaignTimeControlMode Mode;
            public readonly FrontPace.State S = new FrontPace.State();
            public Game(CampaignTimeControlMode mode) { Mode = mode; }
            public CampaignTimeControlMode Frame(bool waits, int danger)
            {
                CampaignTimeControlMode? next = FrontPace.Next(S, Mode, waits, danger);
                if (next != null) Mode = next.Value;
                return Mode;
            }
            /// <summary>So many frames; the first in which the mode isn't as it should be, or -1.</summary>
            public int Frames(int n, bool waits, int danger, Func<CampaignTimeControlMode, bool> ok)
            {
                for (int i = 0; i < n; i++) if (!ok(Frame(waits, danger))) return i;
                return -1;
            }
        }

        public string[] All()
        {
            try
            {
                Check(Modes.Length == 7 && Fast.Length == 3 && Still.Length == 2 && Normal.Length == 2, "the game has the seven modes these checks know: three fast, two at normal speed, two that stand; found " + string.Join(", ", Modes));
                Nothing();
                OneDanger();
                Paused();
                MyOwnSpeed();
                SeveralDangers();
                NoAnswer();
                SwitchedOff();
                ClockAndPace();
                ByChance();
            }
            catch (Exception e) { Check(false, "contract 2, FrontPace: ended early: " + e); }
            return _lines.ToArray();
        }

        private void Nothing()
        {
            var bad = new List<string>();
            foreach (CampaignTimeControlMode m in Modes) foreach (int danger in new[] { 0, 7 })
            {
                var g = new Game(m);
                int at = g.Frames(50, false, danger, x => x == m);
                if (at >= 0) bad.Add(m + " became " + g.Mode + " in frame " + at);
            }
            Check(bad.Count == 0, "lieutenant.task-slows: while no danger waits every mode of the game stays as I have it" + Found(bad));
            bad.Clear();
            foreach (CampaignTimeControlMode from in Modes) foreach (CampaignTimeControlMode to in Modes)
            {
                var g = new Game(from);
                g.Frame(false, 0);
                g.Mode = to;
                if (g.Frames(5, false, 0, x => x == to) >= 0) bad.Add(from + " to " + to + " became " + g.Mode);
            }
            Check(bad.Count == 0, "lieutenant.task-slows: and so does every change of mine from one to another" + Found(bad));
        }

        private void OneDanger()
        {
            var bad = new List<string>();
            var back = new List<string>();
            foreach (CampaignTimeControlMode m in Fast) foreach (int after in new[] { 0, 4 })
            {
                var g = new Game(m);
                g.Frame(false, 0);
                CampaignTimeControlMode slowed = g.Frame(true, 4);
                if (!IsNormal(slowed)) bad.Add(m + " became " + slowed);
                if (g.Frames(300, true, 4, IsNormal) >= 0) bad.Add(m + " was slowed, then became " + g.Mode);
                if (after == 0) Note("lieutenant.task-slows: " + m + " is slowed to " + slowed);
                CampaignTimeControlMode then = g.Frame(false, after);
                if (then != m) back.Add(m + " came back as " + then);
                if (g.Frames(50, false, after, x => x == m) >= 0) back.Add(m + " came back, then became " + g.Mode);
            }
            Check(bad.Count == 0, "lieutenant.task-slows: a danger brings each fast mode down to normal speed in the same frame, neither to a stop nor back while it waits" + Found(bad));
            Check(back.Count == 0, "lieutenant.task-slows: when the answer is there the game goes on at once in exactly the mode I had" + Found(back));
            bad.Clear();
            foreach (CampaignTimeControlMode m in Normal)
            {
                var g = new Game(m);
                g.Frame(false, 0);
                if (g.Frames(50, true, 1, x => x == m) >= 0 || g.Frames(50, false, 1, x => x == m) >= 0) bad.Add(m + " became " + g.Mode);
            }
            Check(bad.Count == 0, "lieutenant.task-slows: a game at normal speed stays as it is, during the danger and after it" + Found(bad));

            // no frame before the danger, and an answer that comes in the frame after it
            bad.Clear();
            foreach (CampaignTimeControlMode m in Fast)
            {
                var g = new Game(m);
                g.Frame(true, 1);
                bool slowed = IsNormal(g.Mode);
                g.Frame(false, 1);
                if (!slowed || g.Mode != m) bad.Add(m + ": slowed " + slowed + ", then " + g.Mode);
                g.Frame(false, 1);
                if (g.Mode != m) bad.Add(m + ": a frame later " + g.Mode);
            }
            Check(bad.Count == 0, "lieutenant.task-slows: an answer one frame after the danger gives the speed back as well, also in a game just begun" + Found(bad));

            // what it had for one danger isn't what it gives back after another
            bad.Clear();
            foreach (CampaignTimeControlMode m in Fast) foreach (CampaignTimeControlMode n in Fast)
            {
                var g = new Game(m);
                g.Frame(true, 1);
                g.Frame(false, 1);
                g.Mode = n;
                g.Frame(false, 1);
                g.Frame(true, 2);
                bool slowed = IsNormal(g.Mode);
                g.Frame(false, 2);
                if (!slowed || g.Mode != n) bad.Add("first " + m + ", then " + n + ": slowed " + slowed + ", came back as " + g.Mode);
            }
            Check(bad.Count == 0, "lieutenant.task-slows: a second danger gives back what I had before the second, not before the first" + Found(bad));
            bad.Clear();
            foreach (CampaignTimeControlMode m in Normal)
            {
                var g = new Game(Fast[0]);
                g.Frame(true, 1);
                g.Frame(false, 1);
                g.Mode = m;
                g.Frame(false, 1);
                g.Frame(true, 2);
                g.Frame(false, 2);
                if (g.Mode != m || g.Frames(5, false, 2, x => x == m) >= 0) bad.Add(m + " became " + g.Mode);
            }
            Check(bad.Count == 0, "lieutenant.task-slows: nor does a danger at normal speed bring back a fast mode of an earlier one" + Found(bad));
        }

        private void Paused()
        {
            var bad = new List<string>();
            foreach (CampaignTimeControlMode m in Still)
            {
                var g = new Game(m);
                g.Frame(false, 0);
                if (g.Frames(100, true, 1, IsStill) >= 0) bad.Add(m + " during the danger: " + g.Mode);
                if (g.Frames(100, false, 1, x => x == m) >= 0) bad.Add(m + " after it: " + g.Mode);
            }
            Check(bad.Count == 0, "lieutenant.task-slows: a game I have paused is never started, neither by a danger nor by its answer" + Found(bad));
            bad.Clear();
            var after = new List<string>();
            foreach (CampaignTimeControlMode m in Fast) foreach (CampaignTimeControlMode s in Still)
            {
                var g = new Game(m);
                g.Frame(true, 1);
                g.Mode = s;
                if (g.Frames(100, true, 1, IsStill) >= 0) bad.Add(m + ", then I pause (" + s + "), the danger still waits: " + g.Mode);
                if (g.Frames(100, false, 1, IsStill) >= 0) bad.Add(m + ", then I pause (" + s + "), the answer is there: " + g.Mode);
                foreach (CampaignTimeControlMode f in Fast)
                {
                    g = new Game(m);
                    g.Frame(true, 1);
                    g.Mode = s;
                    g.Frame(true, 1);
                    g.Frame(false, 1);
                    g.Frame(false, 1);
                    g.Mode = f;
                    if (g.Frames(20, false, 1, x => x == f) >= 0) after.Add("paused as " + s + ", went on as " + f + ": " + g.Mode);
                }
            }
            Check(bad.Count == 0, "lieutenant.task-slows: when I pause while a danger waits, the game stands until I let it go on, also when the answer comes meanwhile" + Found(bad));
            Check(after.Count == 0, "lieutenant.task-slows: and then goes on as fast as I say" + Found(after));

            // back from a pause, mine or the game's own, at the speed the danger had set: the slowing goes on
            bad.Clear();
            after.Clear();
            foreach (CampaignTimeControlMode m in Fast) foreach (CampaignTimeControlMode s in Still) foreach (int pauses in new[] { 1, 2, 5 })
            {
                var g = new Game(m);
                g.Frame(false, 0);
                CampaignTimeControlMode slow = g.Frame(true, 1);
                for (int i = 0; i < pauses; i++)
                {
                    g.Mode = s;
                    if (g.Frames(1 + i, true, 1, IsStill) >= 0) bad.Add(m + ", pause " + (i + 1) + ": " + g.Mode);
                    g.Mode = slow;
                    if (g.Frames(1 + 2 * i, true, 1, IsNormal) >= 0) bad.Add(m + ", after pause " + (i + 1) + ": " + g.Mode);
                }
                g.Frame(false, 1);
                CampaignTimeControlMode on = g.Mode;
                if (!Back(on, m, true) || g.Frames(20, false, 1, x => x == on) >= 0) bad.Add(m + ", " + pauses + " pauses (" + s + "), then answered: " + g.Mode);

                // the answer comes during the last pause
                g = new Game(m);
                g.Frame(false, 0);
                slow = g.Frame(true, 1);
                for (int i = 0; i < pauses; i++)
                {
                    g.Mode = slow;
                    g.Frame(true, 1);
                    g.Mode = s;
                    g.Frame(true, 1);
                }
                if (g.Frames(30, false, 1, IsStill) >= 0) after.Add(m + ", answered in a pause (" + s + "): it became " + g.Mode);
                g.Mode = slow;
                g.Frame(false, 1);
                on = g.Mode;
                if (!Back(on, m, true) || g.Frames(20, false, 1, x => x == on) >= 0) after.Add(m + ", answered in pause " + pauses + " (" + s + "), then it goes on: " + g.Mode);
            }
            Check(bad.Count == 0, "lieutenant.task-slows: a pause during a danger, one or several, mine or the game's own (a menu, a fight), ends nothing: back at the speed the danger had set the slowing goes on, and the answer gives fast-forward back" + Found(bad));
            Check(after.Count == 0, "lieutenant.task-slows: when the answer comes during a pause the game stays paused, and once it goes on it runs as I had it before the danger" + Found(after));

            // I press play while it is slowed, with a pause before it or without: the same speed, perhaps another kind of it
            bad.Clear();
            foreach (CampaignTimeControlMode m in Fast) foreach (CampaignTimeControlMode n in Normal) foreach (bool pause in new[] { false, true }) foreach (bool answeredFirst in new[] { false, true })
            {
                if (answeredFirst && !pause) continue;
                var g = new Game(m);
                g.Frame(false, 0);
                g.Frame(true, 1);
                if (pause)
                {
                    g.Mode = CampaignTimeControlMode.Stop;
                    g.Frame(true, 1);
                    if (answeredFirst) g.Frame(false, 1);
                }
                g.Mode = n;
                if (!answeredFirst && g.Frames(10, true, 1, IsNormal) >= 0) bad.Add(m + ", " + n + " pressed while the danger waits: " + g.Mode);
                g.Frame(false, 1);
                CampaignTimeControlMode on = g.Mode;
                if (!Back(on, m, true) || g.Frames(20, false, 1, x => x == on) >= 0) bad.Add(m + (pause ? ", paused" : "") + (answeredFirst ? ", answered, " : ", ") + n + " pressed" + (answeredFirst ? "" : ", answered") + ": " + on + ", then " + g.Mode);
            }
            Check(bad.Count == 0, "lieutenant.task-slows: play pressed in a game that is slowed is no other speed: after the answer it goes on as fast as I had it, in that mode or in the fast one I can stop, never slower" + Found(bad));

            // a pause that begins before the danger
            bad.Clear();
            after.Clear();
            foreach (CampaignTimeControlMode m in Fast.Concat(Normal)) foreach (CampaignTimeControlMode s in Still) foreach (int before in new[] { 0, 1, 5 })
            {
                var g = new Game(m);
                g.Frames(3, false, 0, x => true);
                g.Mode = s;
                g.Frames(before, false, 0, x => true);   // none: the pause and the danger come in the same frame
                if (g.Frames(10, true, 1, IsStill) >= 0 || g.Frames(before, false, 1, x => x == s) >= 0) bad.Add(m + ", paused, danger and answer in the pause: " + g.Mode);
                g.Mode = m;
                if (g.Frames(20, false, 1, x => x == m) >= 0) bad.Add(m + ", paused, danger and answer in the pause, then it goes on: " + g.Mode);

                g = new Game(m);
                g.Frames(3, false, 0, x => true);
                g.Mode = s;
                g.Frames(before, false, 0, x => true);
                g.Frame(true, 1);
                g.Mode = m;   // it goes on as before the pause: nobody pressed anything new
                if (g.Frames(20, true, 1, IsNormal) >= 0) after.Add(m + ", paused, danger, goes on as before: " + g.Mode);
                g.Frame(false, 1);
                if (g.Mode != m || g.Frames(20, false, 1, x => x == m) >= 0) after.Add(m + ", paused, danger, went on as before, answered: " + g.Mode);
            }
            Check(bad.Count == 0, "lieutenant.task-slows: a pause that begins before the danger, or in the same frame, and ends after its answer: the game goes on as it was, as if there had been no danger" + Found(bad));
            Check(after.Count == 0, "lieutenant.task-slows: a pause that begins before the danger, or in the same frame, and ends while it waits: going on as fast as before is no new word of mine, so it is slowed then, and the answer gives it back" + Found(after));

            // another speed than before is my word
            bad.Clear();
            foreach (CampaignTimeControlMode n in Normal) foreach (CampaignTimeControlMode f in Fast) foreach (bool pause in new[] { false, true })
            {
                var g = new Game(n);
                g.Frame(false, 0);
                if (pause) g.Mode = CampaignTimeControlMode.Stop;
                g.Frame(true, 1);
                g.Mode = f;
                if (g.Frames(20, true, 1, x => x == f) >= 0 || g.Frames(5, false, 1, x => x == f) >= 0) bad.Add(n + (pause ? ", paused," : "") + " when the danger came, then " + f + " pressed: " + g.Mode);
                g.Frame(true, 2);
                if (!IsNormal(g.Mode)) bad.Add(n + ", " + f + " pressed, and the next danger: " + g.Mode);

                g = new Game(f);
                g.Frame(true, 1);
                g.Mode = f;
                g.Frame(true, 1);
                g.Mode = CampaignTimeControlMode.Stop;
                g.Frame(true, 1);
                g.Mode = n;
                g.Frame(true, 1);
                g.Frame(false, 1);
                if (g.Mode != n || g.Frames(5, false, 1, x => x == n) >= 0) bad.Add(f + ", sped up again, paused, went on as " + n + ", answered: " + g.Mode);
            }
            Check(bad.Count == 0, "lieutenant.task-slows: another speed than the one before the pause counts for that danger: fast-forward where it ran at normal speed, normal speed where I had sped it up; and the next danger slows it down" + Found(bad));
        }

        private void MyOwnSpeed()
        {
            List<string> stays = new List<string>(), answered = new List<string>(), next = new List<string>(), down = new List<string>();
            foreach (CampaignTimeControlMode m in Fast) foreach (CampaignTimeControlMode f in Fast)
            {
                var g = new Game(m);
                g.Frames(3, true, 1, x => true);
                g.Mode = f;
                if (g.Frames(200, true, 1, x => x == f) >= 0) stays.Add(m + ", slowed, then " + f + " pressed: " + g.Mode);
                g.Frame(false, 1);
                if (g.Mode != f || g.Frames(5, false, 1, x => x == f) >= 0) answered.Add(m + ", slowed, " + f + " pressed, answered: " + g.Mode);
                g.Frame(true, 2);
                if (!IsNormal(g.Mode)) next.Add("a danger after it: " + g.Mode);
                g.Frame(false, 2);
                if (g.Mode != f) next.Add("the danger after it, answered: " + g.Mode + ", not " + f);

                // a new danger while the first, for which I sped it up, still waits
                g = new Game(m);
                g.Frame(true, 5);
                g.Mode = f;
                g.Frame(true, 5);
                g.Frame(true, 6);
                if (!IsNormal(g.Mode)) next.Add("a danger while the first waits: " + g.Mode);
                g.Frame(false, 6);
                if (g.Mode != f) next.Add("and answered: " + g.Mode + ", not " + f);

                // up, down again, up again
                foreach (CampaignTimeControlMode n in Normal)
                {
                    g = new Game(m);
                    g.Frame(true, 1);
                    g.Mode = f;
                    g.Frame(true, 1);
                    g.Mode = n;
                    if (g.Frames(20, true, 1, x => x == n) >= 0) down.Add("sped up to " + f + ", then " + n + ": " + g.Mode);
                    g.Mode = f;
                    if (g.Frames(20, true, 1, x => x == f) >= 0) down.Add("and up again: " + g.Mode);
                    g.Mode = n;
                    g.Frame(true, 1);
                    if (g.Frames(20, false, 1, x => x == n) >= 0) down.Add("sped up to " + f + ", then " + n + ", answered: " + g.Mode);
                }
                // paused after it, and up again
                g = new Game(m);
                g.Frame(true, 1);
                g.Mode = f;
                g.Frame(true, 1);
                g.Mode = CampaignTimeControlMode.Stop;
                if (g.Frames(5, true, 1, IsStill) >= 0) down.Add("sped up, then paused: " + g.Mode);
                g.Mode = f;
                if (g.Frames(20, true, 1, x => x == f) >= 0) down.Add("sped up, paused, sped up: " + g.Mode);
                g = new Game(m);
                g.Frame(true, 1);
                g.Mode = CampaignTimeControlMode.Stop;
                g.Frame(true, 1);
                g.Mode = f;
                if (g.Frames(20, true, 1, x => x == f) >= 0) down.Add("slowed, paused, then sped up to " + f + ": " + g.Mode);
                g.Frame(false, 1);
                if (g.Mode != f) down.Add("slowed, paused, then sped up to " + f + ", answered: " + g.Mode);
            }
            Check(stays.Count == 0, "lieutenant.task-slows: when I speed the game up again while a danger waits, it stays as I set it for that danger" + Found(stays));
            Check(answered.Count == 0, "lieutenant.task-slows: and the answer changes nothing in it" + Found(answered));
            Check(next.Count == 0, "lieutenant.task-slows: that holds for that danger only: the next one, after it or while it still waits, slows the game down again and gives back what I had chosen" + Found(next));
            Check(down.Count == 0, "lieutenant.task-slows: up, down, up again and a pause of mine during one danger: the game stays as I last set it, and after the answer it doesn't run faster than that" + Found(down));
        }

        private void SeveralDangers()
        {
            List<string> over = new List<string>(), after = new List<string>();
            foreach (CampaignTimeControlMode m in Fast)
            {
                var g = new Game(m);
                g.Frame(false, 0);
                for (int d = 1; d <= 10; d++) if (g.Frames(4, true, d, IsNormal) >= 0) over.Add(m + ", danger " + d + ": " + g.Mode);
                g.Frame(false, 10);
                if (g.Mode != m) over.Add(m + " came back as " + g.Mode);

                g = new Game(m);
                for (int d = 1; d <= 20; d++)
                {
                    if (g.Frames(1 + d % 3, true, d, IsNormal) >= 0) after.Add(m + ", danger " + d + ": " + g.Mode);
                    if (g.Frames(1 + d % 2, false, d, x => x == m) >= 0) after.Add(m + ", danger " + d + " answered: " + g.Mode);
                }
            }
            Check(over.Count == 0, "lieutenant.task-slows: ten dangers that overlap keep the game at normal speed, and after the last the mode I had before the first is back" + Found(over));
            Check(after.Count == 0, "lieutenant.task-slows: twenty dangers one after the other slow it down each time and give it back exactly each time" + Found(after));

            // two games side by side: each its own memory
            var one = new Game(CampaignTimeControlMode.StoppableFastForward);
            var two = new Game(CampaignTimeControlMode.UnstoppableFastForward);
            one.Frame(true, 1);
            two.Frame(true, 1);
            one.Mode = CampaignTimeControlMode.StoppableFastForward;
            one.Frame(true, 1);
            bool slow = IsNormal(two.Frame(true, 1));
            two.Frame(false, 1);
            Check(slow && two.Mode == CampaignTimeControlMode.UnstoppableFastForward && one.Mode == CampaignTimeControlMode.StoppableFastForward, "contract 2: what I had and what I sped up stands in the State it is given, not beside it: a new State knows of neither; found " + one.Mode + " and " + two.Mode);
        }

        private void NoAnswer()
        {
            var bad = new List<string>();
            foreach (CampaignTimeControlMode m in Fast)
            {
                var g = new Game(m);
                int at = g.Frames(20000, true, 1, IsNormal);
                if (at >= 0) bad.Add(m + ": " + g.Mode + " in frame " + at);
                g.Frame(false, 1);
                if (g.Mode != m) bad.Add(m + " came back as " + g.Mode);
            }
            Check(bad.Count == 0, "lieutenant.task-slows: an answer that doesn't come leaves the game at normal speed as long as the danger waits, and once nothing waits any more it goes on as I had it" + Found(bad));
        }

        private void SwitchedOff()
        {
            Check(FrontWakesUnitShapes.Setting(typeof(FrontPace), "On") == 1, "lieutenant.task-slows-on: FrontPace.On is set unless I switch it off");
            if (!FrontWakesUnitShapes.Set(typeof(FrontPace), "On", 0))
            {
                Check(false, "lieutenant.task-slows-on: FrontPace.On can't be switched off");
                return;
            }
            try
            {
                var bad = new List<string>();
                foreach (CampaignTimeControlMode m in Modes)
                {
                    var g = new Game(m);
                    if (g.Frames(50, true, 1, x => x == m) >= 0 || g.Frames(5, false, 1, x => x == m) >= 0) bad.Add(m + " became " + g.Mode);
                }
                Check(bad.Count == 0, "lieutenant.task-slows-on: with the switch at 0 no danger touches the game's speed, in any mode" + Found(bad));
            }
            finally { FrontWakesUnitShapes.Set(typeof(FrontPace), "On", 1); }
            var on = new Game(CampaignTimeControlMode.StoppableFastForward);
            Check(IsNormal(on.Frame(true, 1)), "lieutenant.task-slows-on: with the switch at 1 it does; found " + on.Mode);
        }

        /// <summary>The clock's DangerWaits and Danger, given to FrontPace as they are.</summary>
        private void ClockAndPace()
        {
            var bad = new List<string>();
            foreach (CampaignTimeControlMode m in Fast)
            {
                var real = new DateTime(2026, 12, 30, 14, 0, 0, DateTimeKind.Utc);
                var c = new FrontClock();
                c.Looked(5000, real);
                c.Answered();
                var g = new Game(m);
                CampaignTimeControlMode F(double seconds) => g.Frame(c.DangerWaits(real.AddSeconds(seconds)), c.Danger);
                FrontNews D(double hours) => new FrontNews { Hours = hours, Kind = "limit", Text = "Enemies near Halbarad.", Lord = "lord_halbarad", Danger = true };
                void Is(CampaignTimeControlMode now, bool slow, string what) { if (slow ? !IsNormal(now) : now != m) bad.Add(m + ", " + what + ": " + now); }
                Is(F(1), false, "before");
                c.Add(D(5001));
                Is(F(2), true, "a danger comes");
                c.Take();
                c.Looked(5001, real.AddSeconds(3));
                Is(F(30), true, "it is asked");
                c.Answered();
                Is(F(31), false, "answered");
                c.Add(D(5002));
                Is(F(40), true, "a second danger");
                c.Take();
                c.Looked(5002, real.AddSeconds(41));
                c.Failed(real.AddSeconds(230));
                Is(F(231), true, "its answer failed once");
                c.Take();
                c.Looked(5002, real.AddSeconds(232));
                Is(F(233), true, "asked again");
                c.Failed(real.AddSeconds(420));
                Is(F(421), false, "failed twice");
                c.Add(D(5003));
                Is(F(430), true, "a third danger");
                g.Mode = m;
                Is(F(431), false, "I press " + m + " again");
                c.Add(D(5003));
                Is(F(432), true, "a fourth while the third waits");
                c.Take();
                c.Looked(5003, real.AddSeconds(433));
                c.Answered();
                Is(F(434), false, "both answered");

                // all thirty answers gone
                double at = 500;
                for (int looks = 0; looks < 40 && c.Left(real.AddSeconds(at)) > 0; looks++)   // never without an end, whatever the code counts
                {
                    c.Add(D(5004));
                    c.Take();
                    c.Looked(5004, real.AddSeconds(at));
                    c.Answered();
                    at += 10;
                }
                Is(F(at), false, "the last answer of the hour is there");
                c.Add(D(5005));
                Is(F(at + 1), false, "a danger with no answer left");
                for (double x = at + 30; x < at + 600; x += 30) Is(F(x), false, "some minutes later");
                for (double x = at + 600; x < at + 3700; x += 30) c.Left(real.AddSeconds(x));
                Is(F(at + 3700), true, "there are answers again, and it still stands");
                c.Take();
                c.Looked(5005, real.AddSeconds(at + 3701));
                c.Answered();
                Is(F(at + 3702), false, "and it is answered");
            }
            Check(bad.Count == 0, "lieutenant.task-slows: the clock and the pace together: slowed from the moment a danger comes until it is answered or given up, anew for the next one, and I have my speed back after each" + Found(bad));
        }

        /// <summary>
        /// Clicks, pauses, dangers and answers by chance, held against the rule as I settled it: a danger slows a fast game, the answer gives back what I had, and only another speed than the one it ran at before
        /// is my word. Where I pressed play or came back from a pause meanwhile, the fast mode I can stop will do as well; fast-forward pressed in the very frame of a danger can be read either way.
        /// </summary>
        private void ByChance()
        {
            var rnd = new Random(20261230);
            var bad = new List<string>();
            int frames = 0, clicks = 0, dangers = 0, pressed = 0, slowed = 0, given = 0, pauses = 0;
            for (int run = 0; run < 400 && bad.Count < 20; run++)
            {
                var g = new Game(Modes[rnd.Next(Modes.Length)]);
                bool waits = false;
                int danger = run * 1000;
                CampaignTimeControlMode? had = null, ran = null;   // what the answer gives back; the last speed it ran at
                CampaignTimeControlMode set = CampaignTimeControlMode.StoppablePlay;   // what the danger set
                bool touched = false;   // since it was slowed I pressed play myself or came back from a pause
                int sped = -1;   // the danger for which I pressed another speed
                var last = new Queue<string>();
                for (int i = 0; i < 500; i++)
                {
                    string what = "";
                    if (rnd.Next(waits ? 6 : 12) == 0)
                    {
                        CampaignTimeControlMode m = IsStill(g.Mode) && ran != null && rnd.Next(3) > 0 ? ran.Value : rnd.Next(3) == 0 ? Still[rnd.Next(2)] : Modes[rnd.Next(Modes.Length)];
                        if (m != g.Mode)   // play pressed at the very kind the danger had set can't be told from no click
                        {
                            g.Mode = m;
                            clicks++;
                            what = "I set " + m + ", ";
                        }
                    }
                    bool isNew = false;
                    if (rnd.Next(waits ? 25 : 10) == 0)
                    {
                        waits = isNew = true;
                        danger++;
                        dangers++;
                        what += "danger " + danger % 1000 + ", ";
                    }
                    else if (waits && rnd.Next(7) == 0)
                    {
                        waits = false;
                        what += "answered, ";
                    }

                    CampaignTimeControlMode was = g.Mode, now = g.Frame(waits, waits || rnd.Next(2) == 0 ? danger : 0);
                    frames++;
                    last.Enqueue(what + was + (now == was ? "" : " -> " + now));
                    if (last.Count > 6) last.Dequeue();
                    string wrong = null;
                    if (IsStill(was))
                    {
                        if (waits || had != null ? !IsStill(now) : now != was) wrong = "a paused game became " + now;
                        touched |= had != null;
                        pauses++;
                    }
                    else
                    {
                        if (!waits)
                        {
                            if (IsNormal(was) && had != null)
                            {
                                if (!Back(now, had.Value, touched || was != set)) wrong = "I had " + had + ", it goes on as " + now;
                                given++;
                            }
                            else if (now != was) wrong = "nothing waits that slowed it, and " + was + " became " + now;
                            had = null;
                        }
                        else if (IsNormal(was))
                        {
                            if (!IsNormal(now)) wrong = "a danger waits, and " + was + " became " + now;
                            touched |= had != null && was != set;
                        }
                        else if (sped == danger)
                        {
                            if (now != was) wrong = "I had pressed another speed for this danger, and " + was + " became " + now;
                        }
                        else
                        {
                            bool press = ran != null && IsNormal(ran.Value) && !isNew, asBefore = ran == null ? isNew : ran == was;
                            if (press && now != was) wrong = "I pressed " + was + " in a game that ran as " + ran + " while this danger waits, and it became " + now;
                            if (asBefore && !IsNormal(now)) wrong = "a danger waits, and the game runs as fast as before it: " + was + " became " + now;
                            if (now != was && !IsNormal(now)) wrong = was + " became " + now;
                            if (now == was)
                            {
                                sped = danger;
                                had = null;
                                pressed++;
                            }
                            else
                            {
                                had = was;
                                set = now;
                                touched = false;
                                slowed++;
                            }
                        }
                        ran = now;
                    }
                    if (wrong == null) continue;
                    bad.Add("run " + run + ", frame " + i + ": " + wrong + " [" + string.Join("; ", last) + "]");
                    break;
                }
            }
            Check(bad.Count == 0, "lieutenant.task-slows: " + frames + " frames by chance with " + clicks + " clicks of mine and " + dangers + " dangers (slowed " + slowed + " times, given back " + given + " times, " + pressed
                  + " times my own word, " + pauses + " frames in a pause): normal speed at most while one waits, as I had it afterwards, my own word last, never started, never faster than I had it" + Found(bad));
            Check(bad.Count > 0 || slowed > 500 && given > 300 && clicks > 3000 && pressed > 300, "the checks themselves: chance slowed the game often enough (" + slowed + " times) and gave it back often enough (" + given + " times)");
        }
    }
}
