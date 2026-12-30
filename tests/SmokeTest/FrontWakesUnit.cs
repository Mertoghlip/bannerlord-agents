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
using TaleWorlds.CampaignSystem;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// What wakes a front I handed to my lieutenant (unit front-wakes, Dec 30): the news between two hours (FrontWakes.Of), when it looks and how many answers it may use (FrontClock), and the
        /// game slowing down for a danger (FrontPace). Written from the entries lieutenant.task-news, .task-danger, .task-host, .task-when, .task-gathers-news, .task-quiet, .task-every-hour,
        /// .task-answers-an-hour, .task-kept-for-danger, .task-used-up, .task-waits, .task-slows, .task-slows-on and section 2 of the contract handed-over. Where they leave something open, a check
        /// takes every reading of it, and a line "note" says how the code reads it. Notes aren't counted.
        /// </summary>
        private static void FrontWakesTests(string root) => new FrontWakesUnit().Run();

        /// <summary>
        /// "SmokeTest --front-wakes [words]": these checks alone, in seconds; with words, only the parts whose name holds one of them ("danger", "other news", "lost", "answers", "clock", "chance",
        /// "between", "limit", "orders", "pace", ...; each part's name and time is printed after it).
        /// </summary>
        private static int FrontWakesAlone(string[] args)
        {
            string root = Path.Combine(Path.GetTempPath(), "BannerlordAgents-smoketest-front-wakes");
            try { Directory.Delete(root, true); } catch { /* first run */ }
            Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", root);
            return FrontWakesAloneRun(root, args.Skip(1).ToArray());   // a separate method, so nothing of the module is touched before the folder is set
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int FrontWakesAloneRun(string root, string[] only)
        {
            Check(Paths.Root == root, "the test writes to its own folder, never the game's (" + Paths.Root + ")");
            new FrontWakesUnit { Only = only }.Run();
            Console.WriteLine(_failures == 0 ? "\nALL OF THESE CHECKS PASSED" : "\n" + _failures + " CHECK(S) FAILED");
            return _failures == 0 ? 0 : 1;
        }

        private sealed class FrontWakesUnit
        {
            // the entries' settings: gathers-news, quiet, answers-an-hour, kept-for-danger, waits, pulls-back
            private const double Gathers = 6, Quiet = 24, PullBack = 0.75;
            private const int Most = 30, Kept = 10, Waits = 90;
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
                Part("looks by chance", LooksByChance);
                Part("nothing new between two hours", NothingNew);
                Part("fights between two hours", Fights);
                Part("sieges between two hours", Sieges);
                Part("hosts between two hours", Hosts);
                Part("lords and food between two hours", LordsAndFood);
                Part("the limit between two hours", TheLimit);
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
                Check(k.Due(H + 1, R.AddHours(9)) == null, "lieutenant.task-gathers-news: these are hours of the game: while it stands for nine real hours, other news goes on waiting; found " + Say(k.Due(H + 1, R.AddHours(9))));
                k = Running();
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
                c.Answered();
                Check(c.Due(H + 2, R.AddMinutes(1).AddSeconds(40)) != null, "lieutenant.task-when: a danger that came while an answer was awaited wakes the task as soon as the answer is there");
                string wrong = Wrong(Look(c, H + 2, R.AddMinutes(1).AddSeconds(40)), new[] { danger, other, third });
                Check(wrong == null, "lieutenant.news-none-lost: what came while an answer was awaited stands in the next look, and what was answered doesn't" + And(wrong));
                Note("lieutenant.task-when: a danger while an answer is awaited is due " + (meanwhile != null ? "at once, before the answer" : "only when the answer is there"));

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
                Note("lieutenant.task-waits: right after Failed, with no other news, it is due " + (after != null ? "at once: " + Say(after) : "not yet"));

                // no second asking before its time
                c = Running();
                c.Add(Piece(H + 1, true));
                Look(c, H + 1, R.AddMinutes(1), false);
                string early = c.Due(H + 1, R.AddMinutes(1)) ?? c.Due(H + 2, R.AddMinutes(1).AddSeconds(30)) ?? c.Due(H + 3, R.AddMinutes(1).AddSeconds(Waits - 1));
                Check(early == null, "lieutenant.task-waits: a danger that was looked at and awaits its answer isn't due a second time before " + Waits + " seconds are over; found " + Say(early));
                Note("lieutenant.task-waits: after " + Waits + " seconds without Answered or Failed the clock asks again by itself: " + (c.Due(H + 3, R.AddMinutes(1).AddSeconds(Waits + 1)) != null ? "yes" : "no"));

                // several in a row
                c = Running();
                var sent = new List<FrontNews> { Piece(H + 1, true) };
                c.Add(sent[0]);
                var bad = new List<string>();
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
                left = c.Left(R.AddMinutes(59));
                Check(left == 0, "lieutenant.task-answers-an-hour: thirty looks from 14:00 on: at 14:59 none is left; found " + left);
                left = c.Left(R.AddMinutes(60).AddSeconds(1));
                Check(left >= 1 && left <= Most, "lieutenant.task-answers-an-hour: at 15:00:01, an hour after the first look, there is at least one again; found " + left);
                int seven = c.Left(R.AddMinutes(67)), end = c.Left(R.AddMinutes(150));
                Note("lieutenant.task-answers-an-hour: thirty looks from 14:00:00 to 14:14:30: at 15:00:01 " + left + " are left, at 15:07 " + seven + " (all: whole hours; some: the last sixty minutes)");
                Check(end == Most, "lieutenant.task-answers-an-hour: two hours after the last look all " + Most + " are there again; found " + end);

                // a failed answer: it counts or it doesn't, but nothing else
                c = new FrontClock();
                c.Add(Piece(H, true));
                Look(c, H, R, false);
                c.Failed(R.AddSeconds(90));
                left = c.Left(R.AddSeconds(91));
                Check(left == Most || left == Most - 1, "lieutenant.task-answers-an-hour: after one look whose answer failed " + (Most - 1) + " or " + Most + " are left; found " + left);
                Note("lieutenant.task-answers-an-hour: an answer that failed counts among the thirty: " + (left == Most - 1 ? "yes" : "no"));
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
                    real = real.AddHours(2.5);
                    Check(!c.UsedUp(real) && c.Left(real) == Most, "lieutenant.task-used-up: when the hour is over there are answers again, and nothing is told; found " + c.Left(real));
                    Check(c.Due(h, real) != null, "lieutenant.task-used-up: a danger that had to wait for answers wakes the task when there are answers again");
                    string wrong = Wrong(Look(c, h, real), waiting);
                    Check(wrong == null, "lieutenant.news-none-lost: what came while the answers were used up is all in that look, the dangers first" + And(wrong));
                    waiting.Clear();
                    real = real.AddHours(2.5);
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
                real = real.AddHours(2.5);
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
                Check(left >= 0 && left <= Most, "contract 2: the real clock goes back a day: the answers left are a number from 0 to " + Most + "; found " + left);
                c.Due(h, back);
                int then = c.Left(back.AddMinutes(125));
                Check(then == Most, "lieutenant.task-used-up: two hours after the real clock was set back a day all answers are there again, not only when that day is over; found " + then);
                Check(c.Due(h, back.AddMinutes(125)) != null, "lieutenant.task-used-up: and the danger that waited wakes the task then");
                string wrong = Wrong(Look(c, h, back.AddMinutes(125)), new[] { d });
                Check(wrong == null, "lieutenant.news-none-lost: the news of before the jump is still there" + And(wrong));
                left = c.Left(back.AddMinutes(126));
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
                    c.Add(Piece(h, true));
                    string due = c.Due(h, back);
                    Check(bad.Count == 0 && left >= 0 && left <= Most && (due != null) == (left > 0), "lieutenant.task-when: the real clock goes back an hour after " + used + " looks: a danger wakes the task if answers are left; left " + left + ", due " + Say(due) + Found(bad));
                    Look(c, h, back);
                    left = c.Left(back.AddMinutes(125));
                    Check(left == Most, "lieutenant.task-answers-an-hour: and two hours later all answers are there; found " + left);
                }
                c = new FrontClock();
                bad.Clear();
                h = H;
                real = R;
                for (int i = 0; i < 60; i++)
                {
                    real = i % 7 == 3 ? real.AddHours(-1) : i % 7 == 5 ? real.AddHours(1) : real.AddSeconds(30);
                    h += 1;
                    c.Add(Piece(h, true));
                    left = c.Left(real);
                    if (left < 0 || left > Most) bad.Add("step " + i + ": " + left + " left");
                    if ((c.Due(h, real) != null) != (left > 0)) bad.Add("step " + i + ": " + left + " left, due " + Say(c.Due(h, real)));
                    if (left > 0) Look(c, h, real);
                }
                Check(bad.Count == 0, "contract 2: the real clock jumps back and forward an hour again and again: the number left stays from 0 to " + Most + ", and a danger wakes exactly when one is left" + Found(bad));

                // the laptop slept
                c = new FrontClock();
                h = H;
                real = R;
                bad.Clear();
                Use(c, ref h, ref real, Most, true, bad);
                c.UsedUp(real);
                real = real.AddHours(8);
                Check(c.Left(real) == Most && !c.UsedUp(real), "lieutenant.task-used-up: eight hours later, the laptop slept, all answers are there and nothing is told; found " + c.Left(real));
                Check(c.Due(h, real) == null, "lieutenant.task-when: and with no news and the game at the same hour nothing is due; found " + Say(c.Due(h, real)));
                c.Add(Piece(h + 1));
                Check(c.Due(h + 1, real) == null && c.Due(h + Gathers, real) != null, "lieutenant.task-gathers-news: other news waits its " + Gathers + " hours of the game as always");

                // asleep while an answer was awaited
                c = Running();
                FrontNews before = Piece(H + 1, true), after = Piece(H + 1);
                c.Add(before);
                Look(c, H + 1, R.AddMinutes(1), false);
                c.Add(after);
                c.Failed(R.AddHours(9));
                FrontNews fresh = Piece(H + 2, true);
                c.Add(fresh);
                Check(c.Due(H + 2, R.AddHours(9).AddMinutes(1)) != null, "lieutenant.task-when: an answer that failed because the laptop slept nine hours doesn't stop the next danger");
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

            // ---------- looks by chance ----------

            /// <summary>One way to read what the entries leave open about the clock. The code has to follow one of them all through.</summary>
            private sealed class Reading
            {
                /// <summary>What an hour of real time is: 0 the last sixty minutes, 1 the hour on the wall, 2 an hour that begins with a look.</summary>
                public int Hour;
                /// <summary>While an answer is awaited: 0 nothing is due, 1 only danger is, 2 all is as if it had come.</summary>
                public int Waiting;
                /// <summary>An answer that failed doesn't count.</summary>
                public bool FailedFree;
                /// <summary>Danger takes from the ten that are kept for it first.</summary>
                public bool Apart;

                private readonly List<KeyValuePair<DateTime, bool>> _looks = new List<KeyValuePair<DateTime, bool>>();
                private DateTime _opened = DateTime.MinValue;
                public long Steps;
                public string Why;

                public string Words => new[] { "an hour is the last sixty minutes", "an hour is one of the clock on the wall", "an hour begins with a look" }[Hour] + ", " + (FailedFree ? "a failed answer doesn't count" : "a failed answer counts") + ", "
                                       + new[] { "nothing is due while an answer is awaited", "only danger is due while an answer is awaited", "an awaited answer holds nothing up" }[Waiting] + (Apart ? ", danger uses the ten kept for it first" : "");

                public void New()
                {
                    _looks.Clear();
                    _opened = DateTime.MinValue;
                }

                private bool Counts(DateTime look, DateTime real)
                    => Hour == 0 ? real - look < TimeSpan.FromHours(1) : Hour == 1 ? look.Ticks / TimeSpan.TicksPerHour == real.Ticks / TimeSpan.TicksPerHour : real - _opened < TimeSpan.FromHours(1);

                private void Count(DateTime real, out int other, out int danger)
                {
                    other = danger = 0;
                    foreach (KeyValuePair<DateTime, bool> l in _looks)
                        if (!Counts(l.Key, real)) continue;
                        else if (l.Value) danger++;
                        else other++;
                }

                public int Left(DateTime real)
                {
                    Count(real, out int other, out int danger);
                    return Math.Max(0, Most - other - danger);
                }

                public bool Due(double since, bool danger, bool any, bool awaited, DateTime real)
                {
                    if (awaited && Waiting == 0) return false;
                    Count(real, out int otherLooks, out int dangerLooks);
                    int left = Most - otherLooks - dangerLooks;
                    if (danger) return left > 0;
                    if (awaited && Waiting == 1) return false;
                    bool free = Apart ? otherLooks < Most - Kept && left > Math.Max(0, Kept - dangerLooks) : left > Kept;
                    return free && (since >= Quiet || any && since >= Gathers);
                }

                public void Looked(DateTime real, bool danger)
                {
                    if (Hour == 2 && real - _opened >= TimeSpan.FromHours(1))
                    {
                        _opened = real;
                        _looks.Clear();
                    }
                    _looks.RemoveAll(l => real - l.Key > TimeSpan.FromHours(2));
                    _looks.Add(new KeyValuePair<DateTime, bool>(real, danger));
                }

                public void Failed()
                {
                    if (FailedFree && _looks.Count > 0) _looks.RemoveAt(_looks.Count - 1);
                }
            }

            private void LooksByChance()
            {
                var readings = new List<Reading>();
                for (int hour = 0; hour < 3; hour++) for (int waiting = 0; waiting < 3; waiting++) foreach (bool free in new[] { false, true }) foreach (bool apart in new[] { false, true })
                    readings.Add(new Reading { Hour = hour, Waiting = waiting, FailedFree = free, Apart = apart });
                List<Reading> alive = readings.ToList();
                var rnd = new Random(1230);
                var lost = new List<string>();
                var told = new List<string>();
                int runs = 160, looks = 0, dry = 0, failed = 0;
                long steps = 0;
                double gameHours = 0, realHours = 0;
                bool failedComeAgain = true;

                for (int run = 0; run < runs; run++)
                {
                    var c = new FrontClock();
                    foreach (Reading r in alive) r.New();
                    double hours = 1000 + rnd.Next(0, 40000) * 0.25, last = hours, from = hours;
                    DateTime real = R.AddSeconds(rnd.Next(0, 80000)).AddMilliseconds(rnd.Next(1, 999)), start = real;
                    Look(c, hours, real);
                    foreach (Reading r in alive) r.Looked(real, false);
                    var pending = new List<FrontNews>();
                    var maybe = new List<string>();   // of looks that failed: the next may bring them again
                    int pace = 0, leftBefore = Most;
                    bool mayTell = true;   // answers have been there since I was told last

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
                        real = real.AddMilliseconds(pace == 3 ? rnd.Next(3000, 40000) : rnd.Next(8000, 240000));
                        hours += pace == 0 ? rnd.Next(0, 3) * 0.25 : pace == 2 ? rnd.Next(0, 10) : rnd.Next(0, 9) * 0.25;
                        if (rnd.Next(150) == 0) hours += 45;
                        if (rnd.Next(150) == 0) real = real.AddMinutes(rnd.Next(60, 600));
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
                        Kill(r => r.Due(since, danger, pending.Count > 0, false, real) == (due != null) ? null : (due != null ? "due" : "not due") + " with " + left + " left, " + N(since) + " hours after the last look, " + (danger ? "a danger" : pending.Count > 0 ? "other news" : "no news") + " waiting");
                        bool words = due == null && left > 0 && rnd.Next(40) == 0;   // words of mine for the task
                        if (due == null && !words) continue;

                        List<FrontNews> got = Taken(c);
                        looks++;
                        List<string> marks = Marks(got), again = marks.Where(maybe.Contains).ToList(), fresh = marks.Where(m => !maybe.Contains(m)).OrderBy(m => m, StringComparer.Ordinal).ToList(), want = Marks(pending).OrderBy(m => m, StringComparer.Ordinal).ToList();
                        if (again.Distinct().Count() < maybe.Count) failedComeAgain = false;
                        string wrong = !fresh.SequenceEqual(want) ? "found " + string.Join(", ", fresh.Take(8)) + ", came " + string.Join(", ", want.Take(8)) : again.Count != again.Distinct().Count() ? "a piece of a failed look twice" : DangerFirst(got) ? null : "a danger behind other news: " + Texts(got);
                        if (wrong != null) lost.Add("front " + run + ", look at hour +" + N(hours - from) + ": " + wrong);
                        c.Looked(hours, real);
                        foreach (Reading r in alive) r.Looked(real, danger);
                        last = hours;
                        pending.Clear();
                        if (rnd.Next(2) == 0)
                        {
                            real = real.AddMilliseconds(rnd.Next(1000, 70000));
                            hours += rnd.Next(0, 13) * 0.25;
                            Come(2);
                            bool newDanger = pending.Any(n => n.Danger);
                            string meanwhile = c.Due(hours, real);
                            Kill(r => r.Due(hours - last, newDanger, pending.Count > 0, true, real) == (meanwhile != null) ? null
                                      : (meanwhile != null ? "due" : "not due") + " while an answer is awaited, " + N(hours - last) + " hours after the look, " + (newDanger ? "a danger" : pending.Count > 0 ? "other news" : "no news") + " waiting");
                        }
                        if (rnd.Next(6) == 0)
                        {
                            c.Failed(real);
                            failed++;
                            foreach (Reading r in alive) r.Failed();
                            maybe = marks.Concat(maybe).Distinct().ToList();
                            FrontNews next = Piece(hours, true);
                            pending.Add(next);
                            c.Add(next);
                        }
                        else
                        {
                            c.Answered();
                            maybe.Clear();
                        }
                    }
                    gameHours += hours - from;
                    realHours += (real - start).TotalHours;
                    if (alive.Count == 0) break;
                }

                Reading best = alive.FirstOrDefault() ?? readings.OrderByDescending(r => r.Steps).First();
                Check(alive.Count > 0, "lieutenant.task-when, .task-gathers-news, .task-quiet, .task-answers-an-hour, .task-kept-for-danger: over " + runs + " fronts by chance (" + N(Math.Round(gameHours)) + " hours of the game, " + N(Math.Round(realHours)) + " real ones, " + looks
                      + " looks, " + steps + " questions) the clock is due and counts its answers by one and the same reading of the entries" + (alive.Count > 0 ? "" : "; the nearest of " + readings.Count + " readings (" + best.Words + ") fits " + best.Steps + " times, then not: " + best.Why));
                if (alive.Count > 0) Note("readings that fit the code: " + string.Join("; or ", alive.Take(4).Select(r => r.Words)));
                Check(lost.Count == 0, "lieutenant.news-none-lost: in all " + looks + " looks (" + failed + " with an answer that failed) each piece of news since the last one is there once, the danger first" + Found(lost));
                Check(told.Count == 0, "lieutenant.task-used-up: I am told that the answers are used up only when none is left, and never twice without answers between (they ran out " + dry + " times)" + Found(told));
                Check(alive.Count == 0 || dry > 10 && failed > 50, "the checks themselves: chance brought used-up hours (" + dry + ") and failed answers (" + failed + ")");
                Note("the news of a look that failed always comes again: " + (failedComeAgain ? "yes" : "no"));
            }

            // ---------- what is new between two hours ----------

            // My own picture of an hour, handed to the code as a FrontView. The contract names what a view holds, not the types behind it, so it is filled by name (FrontShapes).
            private sealed class Lord
            {
                public string Id, Name, Besieging;
                public bool InBattle, Attacked, Prisoner, Leads = true;
                public int Men = 400;
                public double Strength = 400, FoodDays = 20, Near;
                public Lord Copy() => (Lord)MemberwiseClone();
            }
            private sealed class Place
            {
                public string Id, Name;
                public bool Ours = true, Besieged, ByUs;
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
            private const string Thar = "town_tharbad", Ash = "castle_ashurz", Nan = "town_nanduhirion", Vil = "village_lond", Near = "castle_bree";

            /// <summary>A calm hour on a front: four lords, two places held, one to take, a village that belongs to it.</summary>
            private static Hour Calm() => new Hour
            {
                Lords = { new Lord { Id = Hal, Name = "Halbarad" }, new Lord { Id = Ing, Name = "Ingold", Men = 380 }, new Lord { Id = Him, Name = "Himrion", Strength = 800, Men = 700 }, new Lord { Id = Fal, Name = "Falborn" } },
                Places = { new Place { Id = Thar, Name = "Tharbad" }, new Place { Id = Ash, Name = "Ashurz" }, new Place { Id = Nan, Name = "Nanduhirion", Ours = false }, new Place { Id = Vil, Name = "Lond Daer" } }
            };

            private static FrontCard Card(double pullBack = PullBack)
            {
                var card = (FrontCard)Activator.CreateInstance(typeof(FrontCard), true);
                FrontShapes.Fill(card, "Name", "orc front");
                FrontShapes.Fill(card, "Goal", "hold Tharbad and Ashurz, take Nanduhirion");
                FrontShapes.Fill(card, "EndsWhen", "Nanduhirion is ours");
                FrontShapes.Fill(card, "Hold", new[] { Thar, Ash });
                FrontShapes.Fill(card, "Take", new[] { Nan });
                FrontShapes.Fill(card, "Places", new[] { Vil });
                FrontShapes.Fill(card, "Lords", new[] { Hal, Ing, Him, Fal });
                FrontShapes.Fill(card, "PullBack", pullBack);
                FrontShapes.Fill(card, "Stay", 3);
                FrontShapes.Fill(card, "ReportDays", 3.0);
                return card;
            }

            private static FrontView View(Hour h)
            {
                if (h == null) return null;
                var v = (FrontView)Activator.CreateInstance(typeof(FrontView), true);
                FrontShapes.Fill(v, "Hours", h.At);
                FrontShapes.Rows(v, "Lords", h.Lords.Select(l => new KeyValuePair<string, object[]>(l.Id, new object[]
                {
                    "Name", l.Name, "InBattle", l.InBattle, "Besieging", l.Besieging, "Leads", l.Leads, "Prisoner", l.Prisoner, "Men", l.Men, "Strength", l.Strength, "FoodDays", l.FoodDays, "Near", l.Near,
                    // beyond the contract, for code whose view has more: who began a fight, and the lord's party, by which the game's news names him
                    "?Attacked", l.Attacked, "?IsAttacked", l.Attacked, "?UnderAttack", l.Attacked, "?Defending", l.Attacked, "?Party", l.Id, "?PartyId", l.Id
                })));
                FrontShapes.Rows(v, "Places", h.Places.Select(p => new KeyValuePair<string, object[]>(p.Id, new object[] { "Name", p.Name, "Ours", p.Ours, "Besieged", p.Besieged || p.ByUs, "BesiegedByUs", p.ByUs, "?InArea", true })));
                FrontShapes.Rows(v, "Hosts", h.Hosts.Select(x => new KeyValuePair<string, object[]>(null, new object[] { "Place", x.Place, "Lords", x.Lords, "Men", x.Men, "Strength", x.Strength })));
                return v;
            }

            private static List<FrontNews> New(Hour now, Hour before, FrontCard card = null, params Trigger[] triggers)
            {
                foreach (Trigger t in triggers) WakeRules.Sort(t);   // as the realm's hour hands them on: each with its finer kind (Sub)
                IEnumerable<FrontNews> got = FrontWakes.Of(View(now), View(before), triggers.ToList(), card ?? Card());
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
                Note("lieutenant.task-danger: a view says that a lord is in a fight, not who began it; the code calls such a fight a danger: " + (got.Any(n => n.Danger) ? "yes" : "no"));
                got = New(b.Then(n => n.L(Ing).InBattle = false), b);
                Check(got.All(n => !n.Danger && n.Kind == "battle"), "lieutenant.task-danger: a fight that is over is no danger; found " + Told(got));
                Note("lieutenant.task-news: a fight that ends is news: " + (got.Count > 0 ? "yes" : "no"));

                // attacked, with everything a caller could say of it
                Hour camp = Calm();
                camp.L(Him).Besieging = Nan;
                camp.P(Nan).ByUs = true;
                got = New(camp.Then(n => n.L(Him).InBattle = n.L(Him).Attacked = true), camp, null,
                          new Trigger { Hours = H + 1, Kind = "battle", Party = Him, Place = Nan, Text = "Battle at Nanduhirion: Grakmaw (Misty Mountain Orcs) attacked the siege camp of Himrion (Kingdom of Arnor and Gondor)." });
                Check(got.Any(n => n.Danger && About(n, a.L(Him))), "lieutenant.task-danger: a siege camp of it that is attacked is danger, and the news names its lord; found " + Told(got));
                got = New(a.Then(n => n.L(Hal).InBattle = n.L(Hal).Attacked = true), a, null,
                          new Trigger { Hours = H + 1, Kind = "battle", Party = Hal, Text = "Battle: Grakmaw (Misty Mountain Orcs) attacked Halbarad (Kingdom of Arnor and Gondor)." });
                Check(got.Any(n => n.Danger && About(n, a.L(Hal))), "lieutenant.task-danger: so is an army of it that is attacked; found " + Told(got));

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
                Note("lieutenant.task-host, a host twice as strong as an hour ago, with twice as many lords: " + Told(New(b.Then(n => { n.Hosts[0].Men = 5200; n.Hosts[0].Strength = 8000; n.Hosts[0].Lords = n.Hosts[0].Lords.Concat(n.Hosts[0].Lords.Select(x => x + " the Younger")).ToArray(); }), b)));
                Note("lieutenant.task-host, a host that goes from Ashurz to Tharbad: " + Told(New(b.Then(n => n.Hosts[0].Place = Thar), b)));
                got = New(b.Then(n => n.Hosts.Clear()), b);
                Note("lieutenant.task-host, a host that is gone: " + Told(got));
                Check(got.All(n => !n.Danger), "lieutenant.task-danger: a host that is gone is no danger; found " + Told(got));
                Hour gone = b.Then(n => n.Hosts.Clear());
                got = New(gone.Then(n => n.Hosts.Add(new Host { Place = Ash })), gone);
                Check(got.Any(n => n.Kind == "host" && About(n, a.P(Ash))), "lieutenant.task-news: one that was gone and gathers there again is news again; found " + Told(got));
            }

            private static void Gone(Lord l, bool prisoner)
            {
                l.Prisoner = prisoner;
                l.Leads = l.InBattle = l.Attacked = false;
                l.Besieging = null;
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
                got = New(b.Then(n => { Lord l = n.L(Hal); l.Prisoner = false; l.Leads = true; l.Men = 40; l.Strength = 40; l.FoodDays = 12; }), b);
                Check(got.All(n => !n.Danger), "lieutenant.task-danger: a lord who leads a party again, with no enemies near, is no danger; found " + Told(got));
                Note("lieutenant.task-news: a lord who leads a party again: " + Told(got));

                // food
                Hour hungry = a.Then(n => n.L(Him).FoodDays = 0);
                got = New(hungry, a);
                Check(got.Count == 1 && got[0].Kind == "food" && About(got[0], a.L(Him)) && !got[0].Danger, "lieutenant.task-news: a lord's food that runs out (none left) is news of the kind food, once, no danger; found " + Told(got));
                got = New(hungry.Then(), hungry);
                Check(got.Count == 0, "lieutenant.task-news: and isn't told again each hour; found " + Told(got));
                got = New(a.Then(n => n.L(Him).FoodDays = 19), a);
                Check(got.Count == 0, "lieutenant.task-news: food for 19 days doesn't run out; found " + Told(got));
                var tells = new List<string>();
                Hour x = a;
                for (double days = 19.5; days >= 0; days -= 0.5)
                {
                    Hour y = x.Then(n => n.L(Him).FoodDays = days, 12);
                    if (New(y, x).Any(n => n.Kind == "food")) tells.Add(N(days));
                    x = y;
                }
                Check(tells.Count >= 1 && tells.Count <= 3, "lieutenant.task-news: food that goes down by half a day at a time from 20 days to none is told, and not at every step; told at " + (tells.Count == 0 ? "no step" : string.Join(", ", tells.Take(6)) + " days"));
                Note("lieutenant.task-news: food is told first when it is down to " + (tells.FirstOrDefault() ?? "-") + " days");
            }

            private void TheLimit()
            {
                Hour a = Calm();   // Halbarad has a strength of 400, so his limit is at 300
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
                Note("lieutenant.task-danger: enemies who go away: " + Told(w) + "; from 0.8 to 8 times his strength: " + Told(New(c.Then(n => n.L(Hal).Near = 3200), c)));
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

                // each lord by himself
                Hour one = a.Then(n => n.L(Hal).Near = 350);
                w = New(one.Then(n => n.L(Him).Near = 650), one);
                Check(w.Count == 1 && w[0].Danger && About(w[0], a.L(Him)), "lieutenant.task-danger: another lord's limit reached while the first one's still is: a new danger, for him alone; found " + Told(w));
                w = New(a.Then(n => n.L(Him).Near = 500), a);
                Check(w.Count == 0, "lieutenant.task-danger: each lord has a limit of his own: 500 isn't that of one with 800; found " + Told(w));
                w = New(one.Then(n => n.L(Hal).InBattle = true), one);
                Check(w.Any(n => n.Kind == "battle" && About(n, hal)), "lieutenant.task-news: a lord past his limit who then fights: the fight is news of its own; found " + Told(w));

                // one who has just got a party again
                Hour gone = Calm();
                Gone(gone.L(Hal), true);
                w = New(gone.Then(n => { Lord l = n.L(Hal); l.Prisoner = false; l.Leads = true; l.Strength = 100; l.Men = 100; l.FoodDays = 12; l.Near = 400; }), gone);
                Check(w.Any(n => n.Danger && About(n, hal)), "lieutenant.task-danger: a lord who leads a party again, with four times his strength within a day's march, is in danger from his first hour; found " + Told(w));
            }

            private static Trigger Order(string lord, string text, string kind = "order_ended", string place = null) => new Trigger { Hours = H + 0.5, Kind = kind, Party = lord, Place = place, Text = text };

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
                List<FrontNews> d = New(b, a, null, Order(Him, "Decide on the storm of Nanduhirion: a storm begun now would last about 30 hours if nobody came, long enough for every lord of Misty Mountain Orcs to reach it, even from its farthest castle or town, Gundabad, about 26 hours off. The camp holds its storm until you decide.", "tool", Nan));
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
                Check(d.Any(n => n.Kind == "lord" && About(n, hal)) && d.Any(n => n.Kind == "order"), "lieutenant.task-news: a lord taken, whose order ended with it: both are told; found " + Told(d));
                Trigger[] many = Enumerable.Range(0, 3000).Select(i => i % 1000 == 500 ? Order(Fal, "The order \"Falborn guards Ashurz\" ended: reason " + i + ".") : Order("lord_far_" + i, "The order \"Lord " + i + " guards his castle\" ended: reason " + i + ".")).ToArray();
                d = New(b, a, null, many);
                Check(d.Count == 3 && d.All(n => About(n, a.L(Fal))), "lieutenant.news-none-lost: of 3,000 orders of the realm that ended in one hour the three of its lord are there, and no other; found " + d.Count);
            }

            private void NotItsOwn()
            {
                Hour a = Calm();
                a.Lords.Add(new Lord { Id = Other, Name = "Theorin" });
                var changes = new Dictionary<string, Action<Lord>>
                {
                    ["is in a fight"] = l => l.InBattle = l.Attacked = true, ["is past the limit"] = l => l.Near = 900, ["is taken"] = l => Gone(l, true), ["is beaten"] = l => Gone(l, false), ["has no food left"] = l => l.FoodDays = 0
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

            private static bool Past(Lord l) => l.Leads && l.Near >= PullBack * l.Strength;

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
                            else if (Now()) { l.Prisoner = false; l.Leads = true; l.Men = 100; l.Strength = 4 * rnd.Next(20, 60); l.FoodDays = 12; l.Near = 0; }
                        }
                        else if (Now()) Gone(l, rnd.Next(3) > 0);
                        if (!l.Leads) continue;
                        if (Now()) l.InBattle = !l.InBattle;
                        if (Now()) l.Strength = 4 * rnd.Next(20, 300);
                        if (rnd.Next(3) == 0) l.Near = Math.Max(0, l.Strength * new[] { 0, 0.25, 0.5, 0.75, 0.75, 1, 2.5 }[rnd.Next(7)] + (rnd.Next(3) - 1));
                        if (Now()) l.FoodDays = rnd.Next(2) == 0 ? 0 : rnd.Next(12, 40);
                    }
                    foreach (Place p in n.Places)
                    {
                        if (Now()) { p.Ours = !p.Ours; p.Besieged = p.ByUs = false; }
                        else if (Now()) { if (p.Besieged || p.ByUs) p.Besieged = p.ByUs = false; else if (p.Ours) p.Besieged = true; else p.ByUs = true; }
                    }
                    foreach (string id in new[] { Thar, Ash, Nan, Near })
                        if (Now()) { if (n.Hosts.RemoveAll(x => x.Place == id) == 0) n.Hosts.Add(new Host { Place = id, Men = rnd.Next(1200, 6000), Strength = rnd.Next(3000, 9000) }); }
                    foreach (Host x in n.Hosts) { x.Men += rnd.Next(-9, 10); x.Strength += rnd.Next(-9, 10); }
                }, gap);
            }

            /// <summary>What an hour has to bring by the entries, and what it brings beyond or wrongly.</summary>
            private static void Judge(Hour before, Hour now, List<Trigger> triggers, List<FrontNews> got, List<string> lacks, List<string> toomuch, List<string> danger)
            {
                string at = "hour " + N(now.At) + ": ";
                var card = new HashSet<string> { Hal, Ing, Him, Fal };
                var hold = new HashSet<string> { Thar, Ash };
                foreach (Lord l in now.Lords.Where(l => card.Contains(l.Id)))
                {
                    Lord o = before.L(l.Id);
                    List<FrontNews> his = got.Where(n => About(n, l)).ToList();
                    if (l.InBattle && !o.InBattle && !his.Any(n => n.Kind == "battle")) lacks.Add(at + "the fight of " + l.Name + " isn't told");
                    if ((l.Prisoner && !o.Prisoner || !l.Leads && o.Leads) && !his.Any(n => n.Kind == "lord")) lacks.Add(at + l.Name + " taken or beaten, not told");
                    if (l.Leads && o.Leads && l.FoodDays <= 0 && o.FoodDays >= 12 && !his.Any(n => n.Kind == "food")) lacks.Add(at + "the food of " + l.Name + " isn't told");
                    foreach (string kind in new[] { "battle", "food", "limit" }) if (got.Count(n => n.Kind == kind && His(n, l)) > 1) toomuch.Add(at + kind + " of " + l.Name + " told " + got.Count(n => n.Kind == kind && His(n, l)) + " times");
                    if (Past(l) && !Past(o) && !his.Any(n => n.Danger)) lacks.Add(at + "the limit of " + l.Name + " (" + N(l.Near) + " against " + N(l.Strength) + ", before " + N(o.Near) + " against " + N(o.Strength) + "): no danger");
                }
                foreach (Place p in now.Places)
                {
                    Place o = before.P(p.Id);
                    List<FrontNews> its = got.Where(n => (n.Kind == "siege" || n.Kind == "place") && About(n, p)).ToList();
                    bool was = o.Besieged || o.ByUs, isNow = p.Besieged || p.ByUs;
                    if (isNow && !was && !its.Any(n => n.Kind == "siege" && (n.Danger || !hold.Contains(p.Id) || !p.Besieged))) lacks.Add(at + "the siege of " + p.Name + (hold.Contains(p.Id) ? ", held," : "") + ": " + Told(its));
                    if ((was != isNow || p.Ours != o.Ours) && its.Count == 0) lacks.Add(at + "nothing on " + p.Name);
                }
                foreach (Host x in now.Hosts.Where(x => !before.Hosts.Any(o => o.Place == x.Place)))
                    if (!got.Any(n => n.Kind == "host" && About(n, now.P(x.Place)))) lacks.Add(at + "the host at " + x.Place + " isn't told");
                foreach (Trigger t in triggers.Where(t => card.Contains(t.Party)))
                {
                    bool decision = t.Text.StartsWith("Decide on");
                    if (t.Kind == "tool" && !decision) continue;
                    if (!got.Any(n => n.Kind == (decision ? "decision" : "order") && About(n, now.L(t.Party)))) lacks.Add(at + "not told: " + t.Text);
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
                        case "battle": changed = l != null && l.InBattle != lo.InBattle; break;
                        case "lord": changed = l != null && (l.Prisoner != lo.Prisoner || l.Leads != lo.Leads); break;
                        case "food": changed = l != null && l.FoodDays != lo.FoodDays; break;
                        case "limit": changed = l != null && Past(l) != Past(lo); break;
                        case "siege": case "place": changed = p != null && (p.Besieged != po.Besieged || p.ByUs != po.ByUs || p.Ours != po.Ours); break;
                        case "host": changed = p != null && now.Hosts.Any(x => x.Place == p.Id) != before.Hosts.Any(x => x.Place == p.Id); break;
                        case "order": case "decision": changed = triggers.Any(t => l != null && t.Party == l.Id && (t.Kind == "order_ended" || t.Text.StartsWith("Decide on"))); break;
                        default: changed = false; break;
                    }
                    if (theirs || !changed) toomuch.Add(at + n.Kind + " \"" + n.Text + "\" though " + (theirs ? "he isn't on the card" : "nothing changed there"));
                    if (n.Hours < before.At || n.Hours > now.At) toomuch.Add(at + "news of hour " + N(n.Hours));
                    bool may = n.Kind == "battle" && l != null && l.InBattle || n.Kind == "limit" && l != null && Past(l) || n.Kind == "siege" && p != null && hold.Contains(p.Id) && p.Besieged;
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
                    if (rnd.Next(14) != 0) continue;
                    int k = rnd.Next(3);
                    string text = k == 0 ? "The order \"" + l.Name + " goes on guard\" ended: reason " + ++made + "." : k == 1 ? "Decide on the storm of the hill fort: " + l.Name + "'s camp holds its storm until you decide, case " + ++made + "." : l.Name + " has rested " + ++made + " times: ranks at 90%.";
                    list.Add(new Trigger { Hours = before.At + (now.At - before.At) / 2, Kind = k == 0 ? "order_ended" : "tool", Party = l.Id, Text = text });
                }
                return list;
            }

            private static Hour Front()
            {
                Hour h = Calm();
                h.Lords.Add(new Lord { Id = Other, Name = "Theorin" });
                h.Lords.Add(new Lord { Id = "lord_galenor", Name = "Galenor" });
                h.Places.Add(new Place { Id = Near, Name = "Bree" });
                return h;
            }

            private void HoursByChance()
            {
                var rnd = new Random(45);
                List<string> lacks = new List<string>(), toomuch = new List<string>(), danger = new List<string>();
                int hours = 0, pieces = 0, made = 0, dangers = 0;
                FrontCard card = Card();
                for (int run = 0; run < 60; run++)
                {
                    Hour h = Front();
                    int one = new[] { 4, 9, 25 }[run % 3];
                    for (int i = 0; i < 60; i++)
                    {
                        Hour n = Chance(h, rnd, one, rnd.Next(12) == 0 ? rnd.Next(2, 46) : 1);
                        List<Trigger> triggers = Endings(n, h, rnd, ref made);
                        List<FrontNews> got = New(n, h, card, triggers.ToArray());
                        Judge(h, n, triggers, got, lacks, toomuch, danger);
                        hours++;
                        pieces += got.Count;
                        dangers += got.Count(x => x.Danger);
                        h = n;
                    }
                }
                string of = "over " + hours + " hours by chance on 60 fronts (" + pieces + " pieces of news, " + dangers + " of them danger) ";
                Check(lacks.Count == 0, "lieutenant.task-news, .task-danger: " + of + "every fight that begins, siege, loss, host, lord taken or beaten, limit, hunger, order and question of the card is told" + Found(lacks));
                Check(toomuch.Count == 0, "lieutenant.task-news: " + of + "nothing is told of lords who aren't on the card, and nothing twice or without a change" + Found(toomuch));
                Check(danger.Count == 0, "lieutenant.task-danger: " + of + "nothing is called danger but a fight, a limit that is reached and a siege of a place it holds" + Found(danger));
            }

            /// <summary>From the two hours to the look: what FrontWakes finds goes into the clock, and nothing of it is lost on the way.</summary>
            private void WholeWay()
            {
                var rnd = new Random(33);
                List<string> bad = new List<string>(), late = new List<string>();
                int looks = 0, hours = 0, made = 0, dangers = 0;
                FrontCard card = Card();
                for (int run = 0; run < 12; run++)
                {
                    var c = new FrontClock();
                    Hour h = Front();
                    DateTime real = R.AddMinutes(rnd.Next(0, 600));
                    Look(c, h.At, real);
                    double last = h.At;
                    var pending = new List<FrontNews>();
                    for (int i = 0; i < 400; i++)
                    {
                        Hour n = Chance(h, rnd, 60, rnd.Next(60) == 0 ? 45 : 1);
                        real = real.AddSeconds(rnd.Next(60, 130));
                        List<FrontNews> got = New(n, h, card, Endings(n, h, rnd, ref made).ToArray());
                        foreach (FrontNews x in got)
                        {
                            x.Text += " #" + ++made + "#";
                            pending.Add(x);
                            c.Add(x);
                        }
                        dangers += got.Count(x => x.Danger);
                        hours++;
                        h = n;
                        if (c.Left(real) <= Kept) real = real.AddHours(3);   // I play on later: the answers are not what this is about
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
                    var bench = (FrontPaceBench)own.CreateInstanceAndUnwrap(typeof(FrontPaceBench).Assembly.FullName, typeof(FrontPaceBench).FullName);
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
    internal static class FrontShapes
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

        /// <summary>
        /// The switch of lieutenant.task-slows-on. The contract gives it no name, so it is looked for: something static in FrontPace, or in another class of the task or the settings, with "slow" in its name.
        /// Set to a yes or a no; null when none is found, else its name.
        /// </summary>
        public static string Slows(bool on)
        {
            const BindingFlags still = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            Type[] types;
            try { types = typeof(FrontPace).Assembly.GetTypes(); }
            catch (ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray(); }
            foreach (Type t in types.Where(t => t.Name.StartsWith("Front", StringComparison.Ordinal) || t.Name == "Settings").OrderBy(t => t == typeof(FrontPace) ? 0 : 1))
                foreach (MemberInfo m in t.GetFields(still).Cast<MemberInfo>().Concat(t.GetProperties(still)).Where(m => m.Name[0] != '<' && m.Name.IndexOf("slow", StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    if (t.Name == "Settings" && m.Name.IndexOf("front", StringComparison.OrdinalIgnoreCase) < 0 && m.Name.IndexOf("task", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    var f = m as FieldInfo;
                    var p = m as PropertyInfo;
                    Type kind = f?.FieldType ?? p.PropertyType;
                    if (kind.IsPrimitive)
                    {
                        if (f != null ? f.IsLiteral || f.IsInitOnly : p.GetSetMethod(true) == null) continue;
                        object v = kind == typeof(bool) ? on : Convert.ChangeType(on ? 1 : 0, kind, CultureInfo.InvariantCulture);
                        if (f != null) f.SetValue(null, v);
                        else p.SetValue(null, v);
                        return t.Name + "." + m.Name;
                    }
                    object box = f != null ? f.GetValue(null) : p.GetValue(null);
                    foreach (string inner in new[] { "Value", "Default" }) if (box != null && Fill(box, inner, on ? 1.0 : 0.0, false)) return t.Name + "." + m.Name + "." + inner;
                }
            return null;
        }
    }

    /// <summary>The game slows down for a danger: FrontPace on the game's own modes, in a domain that has its DLLs. Each line it returns is a check ("+" or "-", then its words) or a note (" ").</summary>
    internal sealed class FrontPaceBench : MarshalByRefObject
    {
        public override object InitializeLifetimeService() => null;

        public string[] Run()
        {
            InstalledGame.Find();
            return Checks();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string[] Checks() => new FrontPaceChecks().All();
    }

    /// <summary>The checks of FrontPace themselves; made only once the domain finds the game's DLLs.</summary>
    internal sealed class FrontPaceChecks
    {
        private readonly List<string> _lines = new List<string>();

        private static readonly CampaignTimeControlMode[] Modes = (CampaignTimeControlMode[])Enum.GetValues(typeof(CampaignTimeControlMode));
        private static readonly CampaignTimeControlMode[] Fast = Modes.Where(IsFast).ToArray(), Still = Modes.Where(IsStill).ToArray(), Normal = Modes.Where(IsNormal).ToArray();

        private static bool IsStill(CampaignTimeControlMode m) => m == CampaignTimeControlMode.Stop || m == CampaignTimeControlMode.FastForwardStop;
        private static bool IsNormal(CampaignTimeControlMode m) => m == CampaignTimeControlMode.StoppablePlay || m == CampaignTimeControlMode.UnstoppablePlay;
        private static bool IsFast(CampaignTimeControlMode m) => !IsStill(m) && !IsNormal(m);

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

            // what the entry leaves open, for the reader
            CampaignTimeControlMode fast = CampaignTimeControlMode.StoppableFastForward, play = CampaignTimeControlMode.StoppablePlay, stop = CampaignTimeControlMode.Stop;
            var p = new Game(fast);
            p.Frame(true, 1);
            p.Mode = stop;
            p.Frame(true, 1);
            p.Frame(false, 1);
            p.Mode = play;
            p.Frame(false, 1);
            Note("lieutenant.task-slows: fast, slowed, paused by me, answered, then I press play: the game goes on as " + p.Mode);
            p = new Game(fast);
            p.Frame(true, 1);
            p.Mode = stop;
            p.Frame(true, 1);
            p.Mode = play;
            p.Frame(true, 1);
            p.Frame(false, 1);
            Note("lieutenant.task-slows: fast, slowed, paused by me, play pressed, then answered: the game goes on as " + p.Mode);
            p = new Game(stop);
            p.Frame(true, 1);
            p.Mode = fast;
            p.Frame(true, 1);
            Note("lieutenant.task-slows: paused when the danger came, then fast-forward pressed while it waits: the game goes on as " + p.Mode);
            p = new Game(play);
            p.Frame(true, 1);
            p.Mode = fast;
            p.Frame(true, 1);
            Note("lieutenant.task-slows: normal speed when the danger came, then fast-forward pressed while it waits: the game goes on as " + p.Mode);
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
            string name = FrontShapes.Slows(false);
            if (name == null)
            {
                Note("lieutenant.task-slows-on: not checked: nothing with \"slow\" in its name to switch off was found in the task's classes or the settings, and the contract names none");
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
                Check(bad.Count == 0, "lieutenant.task-slows-on: with the switch at 0 (" + name + ") no danger touches the game's speed, in any mode" + Found(bad));
            }
            finally { FrontShapes.Slows(true); }
            var on = new Game(CampaignTimeControlMode.StoppableFastForward);
            Check(IsNormal(on.Frame(true, 1)), "lieutenant.task-slows-on: with the switch at 1 it does; found " + on.Mode);
        }

        /// <summary>
        /// Clicks, dangers and answers by chance. What the entry settles is held exactly; where it leaves two ways open (I press fast-forward in a game that wasn't running fast when the danger came; I press play after a
        /// pause of mine, for what I had before the danger) either is taken and followed.
        /// </summary>
        private void ByChance()
        {
            var rnd = new Random(20261230);
            var bad = new List<string>();
            int frames = 0, clicks = 0, dangers = 0, open = 0, slowed = 0, given = 0;
            for (int run = 0; run < 400 && bad.Count < 20; run++)
            {
                var g = new Game(Modes[rnd.Next(Modes.Length)]);
                bool waits = false, sure = false;   // sure: what I had must come back; else it may
                int danger = run * 1000, sped = -1, slow = -1;   // for which danger I sped it up, and which one it was slowed for
                CampaignTimeControlMode? had = null;
                bool fastAsItCame = false;
                var last = new Queue<string>();
                for (int i = 0; i < 500; i++)
                {
                    string what = "";
                    if (rnd.Next(waits ? 6 : 12) == 0)
                    {
                        CampaignTimeControlMode m = Modes[rnd.Next(Modes.Length)];
                        if (m != g.Mode && !(had != null && IsNormal(g.Mode) && IsNormal(m)))   // play pressed in a game slowed to play can't be told from no click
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
                    if (isNew)
                    {
                        fastAsItCame = IsFast(was);
                        if (had != null && sure && IsNormal(was)) slow = danger;   // still slowed for the one before: slowed for this one too
                    }
                    if (IsStill(was))
                    {
                        if (waits ? !IsStill(now) : now != was) wrong = "a paused game became " + now;
                        sure = false;
                    }
                    else if (!waits)
                    {
                        if (IsNormal(was) && had != null)
                        {
                            if (now != had.Value && (sure || now != was)) wrong = "I had " + had + (sure ? "" : " or chose " + was) + ", it goes on as " + now;
                            if (sure) given++;
                            else open++;
                        }
                        else if (now != was) wrong = "nothing waits, and " + was + " became " + now;
                        had = null;
                        sure = false;
                    }
                    else if (IsNormal(was))
                    {
                        if (!IsNormal(now)) wrong = "a danger waits, and " + was + " became " + now;
                    }
                    else if (sped == danger)
                    {
                        if (now != was) wrong = "I had sped it up for this danger, and " + was + " became " + now;
                    }
                    else if (slow == danger)
                    {
                        if (now != was) wrong = "I sped it up again (" + was + "), and it became " + now;
                        sped = danger;
                        had = null;
                        sure = false;
                    }
                    else if (fastAsItCame)
                    {
                        if (!IsNormal(now)) wrong = "a new danger, and " + was + " became " + now;
                        slow = danger;
                        had = was;
                        sure = true;
                        slowed++;
                    }
                    else if (now == was)
                    {
                        open++;
                        sped = danger;
                        had = null;
                        sure = false;
                    }
                    else if (IsNormal(now))
                    {
                        open++;
                        slow = danger;
                        had = was;
                        sure = true;
                    }
                    else wrong = was + " became " + now;
                    if (wrong == null) continue;
                    bad.Add("run " + run + ", frame " + i + ": " + wrong + " [" + string.Join("; ", last) + "]");
                    break;
                }
            }
            Check(bad.Count == 0, "lieutenant.task-slows: " + frames + " frames by chance with " + clicks + " clicks of mine and " + dangers + " dangers (slowed " + slowed + " times, given back " + given + " times, " + open
                  + " times open): normal speed at most while one waits, as I had it afterwards, my own word last, never started, never faster than I had it" + Found(bad));
            Check(bad.Count > 0 || slowed > 500 && given > 300 && clicks > 3000, "the checks themselves: chance slowed the game often enough (" + slowed + " times) and gave it back often enough (" + given + " times)");
        }
    }
}
