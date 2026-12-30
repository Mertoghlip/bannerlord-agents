using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using BannerlordAgents;
using Newtonsoft.Json.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Library;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// The order news my lieutenant gets with each message and what I see of it (unit order-news, Dec 30): drawn together, the gravest first, nothing lost without a word. Written from the
        /// entries lieutenant.news-none-lost, .news-together, .news-grave, .news-beyond, .news-answered, .news-for-me, .news-watched, .news-no-new-right, their three settings and the contract
        /// order-news. First what the unit does with news handed to it, which needs no game (OrderNewsChecks); then the way from an hour of the game to the message, the conversation's files
        /// and my window (OrderNewsWay), on the game's own types, bare, in an application domain of its own that finds the game's DLLs in the install (read only, no game started). The texts
        /// are the game's own, from the order library, with made-up names; two bundles are real ones (Fixtures\order-news-*.json).
        /// </summary>
        private static void OrderNewsTests(string root) => OrderNewsRun(root, new string[0]);

        private static void OrderNewsRun(string root, string[] only)
        {
            new OrderNewsChecks(Check) { Only = only }.Run();
            AppDomain own = AppDomain.CreateDomain("order news on its way", null, AppDomain.CurrentDomain.SetupInformation);
            try
            {
                var box = (OrderNewsBox)own.CreateInstanceAndUnwrap(typeof(OrderNewsBox).Assembly.FullName, typeof(OrderNewsBox).FullName);
                foreach (string line in box.Run(Path.Combine(root, "order-news-way"), only))
                    if (line[0] == '(') Console.WriteLine("  " + line); else Check(line[0] == '+', line.Substring(1));
            }
            finally { AppDomain.Unload(own); }
        }

        /// <summary>
        /// "SmokeTest --order-news [words]": these checks alone; with words, only the parts whose name holds one of them ("grave", "chance", "load", ...; each part's name and time is
        /// printed after it).
        /// </summary>
        private static int OrderNewsAlone(string[] args)
        {
            string root = Path.Combine(Path.GetTempPath(), "BannerlordAgents-smoketest-order-news");
            try { Directory.Delete(root, true); } catch { /* first run */ }
            Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", root);
            return OrderNewsAloneRun(root, args.Skip(1).ToArray());   // a separate method, so nothing of the module is touched before the folder is set
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static int OrderNewsAloneRun(string root, string[] only)
        {
            Check(Paths.Root == root, "the test writes to its own folder, never the game's (" + Paths.Root + ")");
            OrderNewsRun(root, only);
            Console.WriteLine(_failures == 0 ? "\nALL OF THESE CHECKS PASSED" : "\n" + _failures + " CHECK(S) FAILED");
            return _failures == 0 ? 0 : 1;
        }
    }

    /// <summary>Order news as the game words it, with made-up names, and what a line that is told must hold. For both halves of the checks; it touches no type of the game.</summary>
    internal static class NewsTexts
    {
        // ---------- names: every one seven letters long, so none is part of another; lords begin with H, places with T, enemies with Z ----------

        private static string Made(char first, int i)
        {
            const string vowels = "aeiou", others = "bdglmnrst";
            int n = (int)((i * 7919L + 12345) % 91125);
            var name = new StringBuilder().Append(first);
            for (int k = 0; k < 3; k++) { name.Append(vowels[n % 5]); n /= 5; name.Append(others[n % 9]); n /= 9; }
            return name.ToString();
        }
        public static string Lord(int i) => Made('H', i);
        public static string Place(int i) => Made('T', i);
        public static string Foe(int i) => Made('Z', i);
        /// <summary>The id of a lord's party, and of a place, as the game gives them beside the text.</summary>
        public static string Party(string lord) => "lord_" + lord + "_party_1";
        public static string Id(string place) => "town_" + place;

        // ---------- what an order says while it runs (the order library's own words) ----------

        public static string Waited(string lord, string at, string came = "5 of 6") => lord + " waited 36 hours near " + at + "; " + came + " lords came. Besieging now.";
        public static string Stayed(string lord, string at, string men = "373") => lord + " has stayed inside " + at + " for at least 4 days with no siege there and no battle: " + men
            + " men, ranks at 57%, wounded 0%. Inside, he takes recruits only at " + at + ", shared with every lord there.";
        public static string Rested(string lord, string at, string men = "410") => lord + " rested 5 days at " + at + ": " + men + " men, ranks at 96%.";
        public static string Relief(string at, string strength = "19,156", string count = "42", string nearest = "Vrakthar, strength 263, 9.5 (9.6 by road) away (could be there in about an hour), on the move; "
                                    + "Gnasha, strength 511, 10.2 (10.3 by road) away (could be there in about 2 hours), on the move; and 40 more (strength 16,812)")
            => "A relief is coming to " + at + ": " + count + " enemy lords and armies within 15 of it or heading for it, strength " + strength + " together, against your side's 18,225 at the siege (the lords camped "
               + "there, or this siege's lords within 6 of it if more; those farther off are not counted). Nearest first: " + nearest + ". The camp may storm now.";
        public static string Decide(string at, string hours = "175") => "Decide on the storm of " + at + ": a storm begun now would last about " + hours + " hours if nobody came, long enough for every lord of Misty Mountain "
            + "Orcs to reach it, even from its farthest castle or town, Helm's Deep, about 136 hours off. The camp holds its storm until you decide: adjust storm_whole_realm 1 to storm knowing they could bring their full "
            + "strength there, or keep the siege and wait. More men do not shorten a storm (the besiegers' blows grow only with the defenders' number), though more men outlast a relief; starving the defenders does (once their "
            + "food is gone a tenth of the garrison falls wounded each day), and so do fewer defenders. Your battle odds question shows every way a storm could go.";
        public static string DecideOthers(string at, string hours = "174") => "Decide on the storm of " + at + ": a storm begun now would last about " + hours + " hours if nobody came, long enough for every lord of other realms, at war "
            + "with you and at peace with Misty Mountain Orcs, whose lords would fight beside its defenders, to reach it, even from their farthest castles or towns: Isengard (its farthest castle or town Orthanc, about 115 hours "
            + "off). The camp holds its storm until you decide: adjust storm_whole_realm 2 to storm knowing they could bring their full strength there, or keep the siege and wait. Your battle odds question shows every way a storm could go.";
        public static string Holds(string lord, string at, string strength = "70,447", string hours = "197") => lord + " holds the storm of " + at + " (the storm guard): enemy strength " + strength + " could reach the camp before a storm begun now "
            + "would end if nobody came, about " + hours + " hours, and, joining one by one or holding back to strike together (the worse of the two), would turn it. It storms the first hour that is no longer so; the relief bars still stand.";
        public static string Besieged(string at, string lord, string strength = "1,640") => at + " is besieged by strength " + strength + ", too strong for " + lord + " to break: the enemies in a fight at the camp are 320% of your side's 512 "
            + "(his order strikes at 80% or less). He shelters in Dale.";
        /// <summary>there: how many hours off the rider is ("an hour", "5 hours"); ours: our side in that fight.</summary>
        public static string Rides(string lord, string foe, string friend = "Nali", string there = "5 hours", string ours = "2,376") => lord + " rides with all haste to relieve " + friend + ", fighting " + foe + " 15 south-east of Erebor (there in about "
            + there + "; the fight should last about 18 hours more with the riders coming in): your side there, with the 6 of your lords riding to it, " + ours + ", against 1,818 with the 2 enemy lords, armies or bands who could "
            + "join it by then. The order resumes once the fight is over.";
        public static string TurnsBack(string lord, string foe, string friend = "Nali", string theirs = "32,035") => lord + " turns back from helping " + friend + " against " + foe + ": the enemies in it and those who could join it are now 4803% of "
            + "your side there (" + theirs + " against 667), and his order turns him back above 100% (help_back_at). His order goes on.";
        public static string Hungry(string lord, string market, string lost = "3") => lord + " has food for 0 days and lost " + lost + " men in 23 hours; the nearest market with food is " + market + ", 8 hours by road.";
        /// <summary>What follows when an order is over and its lord has no next one.</summary>
        public static string Guards(string lord, string at = "Dale") => " " + lord + " goes on guard at " + at + " [town_S1] (a defend order with its usual numbers) until you give him another order.";

        /// <summary>A fight at a camp of ours, as the game's side words it (kind camp_attacked): lords who struck, the defenders who came out, a relief that turned the storm into a battle.</summary>
        public static readonly Func<string, string>[] CampAttacked =
        {
            at => "Your siege camp at " + at + " is attacked: Bolga and 12 more struck. Theirs 19,156, yours 18,225. Nobody leaves this battle until it is over.",
            at => "Your siege camp at " + at + " is attacked: the defenders of " + at + " have come out with Bolga and 12 more. Theirs 19,156, yours 18,225. Nobody leaves this battle until it is over.",
            at => "Your siege camp at " + at + " is attacked: a relief has turned the storm into a battle outside the walls: Bolga and 12 more fight there. Theirs 19,156, yours 18,225. Nobody leaves this battle until it is over."
        };
        private const string Round = " recruits from Dale onward, place by place, to 80% of the ranks and then the clan's own troop lines";
        /// <summary>A recruiting round that ended, and why: as the game tells it while the order's own words stand in it, and as the order tells it itself.</summary>
        public static string[] RoundEnded(string lord, string why) => new[]
        {
            "The order \"" + lord + " recruits\" ended: " + why + ".", "The order \"" + lord + Round + "\" ended: " + why + ".", "The order \"" + lord + Round + ", then defend Dale\" ended: " + why + "; its next order starts.",
            lord + "'s recruit order is over: " + why + "." + Guards(lord)
        };
        /// <summary>The same where an order was to come next and doesn't start: that is an order of ours that failed.</summary>
        public static string[] RoundEndedNoNext(string lord, string why) => new[]
        {
            "The order \"" + lord + Round + ", then defend Dale\" ended: " + why + ", so its next order does not start.", lord + "'s recruit order is over: " + why + ". Its next order does not start." + Guards(lord)
        };
        /// <summary>Why a recruiting round ends, as the game and the older checks have it, and for a reason nobody has listed.</summary>
        public static readonly string[] RoundReasons =
        {
            "the ranks are full (240 men), all of the clan's own troop lines", "volunteers are within reach, but he has too little gold",
            "volunteers are within reach, but he has too little gold: 3,075, and the cheapest of them costs 96; the game keeps a lord from recruiting when paying would leave him below 3,000, ranks at 64%",
            "volunteers are within reach, but his wages are at their cap: 1,240 a day of the 1,250 he may pay (the cap you set), ranks at 71%",
            "volunteers are within reach, but his wages are at their cap: 1,240 a day of the 1,250 his clan lets him pay (the game sets that cap each day from the gold of his clan's leader), ranks at 71%",
            "volunteers are within reach, but his clan's purse is too low: 0, and the game keeps its lords from recruiting below 50, ranks at 40%", "nothing left to recruit within reach, ranks at 88%",
            "Dale can no longer give recruits", "three days at Dale, ranks at 71%", "the road was washed away"
        };
        public static string Fallen(string at, string lord) => at + " has fallen, so " + lord + "'s guard of it is over." + Guards(lord);
        public static string NextRefused(string lord, string at) => lord + "'s next order was refused: " + at + " is no longer an enemy's.";
        public static string NotDone(string lord, string order) => lord + "'s " + order + " order could not be carried out." + Guards(lord);

        // ---------- how an order's end is told ----------

        public static string Supplied(string lord, string at, string food = "379") => "The order \"" + lord + " supply " + at + "\" ended: handed over " + food + " food at " + at + "; its next order starts.";
        public static string Arrived(string lord, string at) => lord + " reached " + at + " as ordered.";
        public static string Taken(string lord, string at, string order = "besiege") => "The order \"" + lord + " " + order + " " + at + "\" ended: the lord was taken prisoner.";

        public static OrderNews.Line Line(double hours, string text, string lord = null, string place = null, string kind = "tool")
            => new OrderNews.Line { Hours = hours, Kind = kind, Text = text, Party = lord == null ? null : Party(lord), Place = place == null ? null : Id(place) };

        // ---------- reading what is told ----------

        /// <summary>The numbers of a text, whole, without the commas in them.</summary>
        public static List<string> Numbers(string text)
            => Regex.Matches(text ?? "", @"\d[\d,]*(?:\.\d+)?").Cast<Match>().Select(m => m.Value.TrimEnd(',').Replace(",", "")).ToList();

        private static readonly string[] Words = { "none", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve" };

        /// <summary>The text has this number, in digits or as a word.</summary>
        public static bool Says(string text, int n)
            => Numbers(text).Contains(n.ToString(CultureInfo.InvariantCulture)) || n > 0 && n < Words.Length && Regex.IsMatch(text ?? "", @"\b" + (n == 1 ? "(one|another|a single)" : Words[n]) + @"\b", RegexOptions.IgnoreCase);

        /// <summary>The text accounts for so many: as one number, or as several that make it up (so many of this kind, so many of that).</summary>
        public static bool Accounts(string text, long rest)
        {
            if (rest <= 0) return false;
            if (rest <= int.MaxValue && Says(text, (int)rest)) return true;
            var reached = new bool[rest + 1];
            reached[0] = true;
            foreach (string w in Numbers(text))
                if (long.TryParse(w, NumberStyles.None, CultureInfo.InvariantCulture, out long n) && n > 0 && n <= rest)
                    for (long at = rest; at >= n; at--) reached[at] |= reached[at - n];
            return reached[rest];
        }

        public static string Flat(string text) => Regex.Replace(text ?? "", @"\s+", " ").Trim();
        public static bool Has(string text, string part) => text != null && text.IndexOf(part, StringComparison.Ordinal) >= 0;
        public static string Short(string text, int most = 220) => text == null ? "(nothing)" : text.Length <= most ? text : text.Substring(0, most) + "...";
        public static string Few(IEnumerable<string> lines, int most = 4)
        {
            List<string> all = (lines ?? new string[0]).ToList();
            return all.Count == 0 ? "(no line)" : string.Join(" / ", all.Take(most).Select(l => Short(l, 160))) + (all.Count > most ? " / ... " + all.Count + " lines" : "");
        }

        /// <summary>
        /// Which of the groups the lines of a message show, in the order of the lines (null: a line that shows none). A line shows a group when it holds its Text ("the line as it is
        /// told", contract OrderNews), whatever stands before or after it.
        /// </summary>
        public static List<OrderNews.Group> Shown(IEnumerable<string> lines, IEnumerable<OrderNews.Group> groups)
        {
            List<KeyValuePair<string, OrderNews.Group>> left = groups.Select(g => new KeyValuePair<string, OrderNews.Group>(Flat(g.Text), g)).OrderByDescending(g => g.Key.Length).ToList();
            var shown = new List<OrderNews.Group>();
            foreach (string l in lines)
            {
                string line = Flat(l);
                int at = left.FindIndex(g => g.Key.Length > 0 && line.IndexOf(g.Key, StringComparison.Ordinal) >= 0);
                shown.Add(at < 0 ? null : left[at].Value);
                if (at >= 0) left.RemoveAt(at);
            }
            return shown;
        }

        /// <summary>
        /// Do these lines stand for all of this news? What they show, line by line, and what the last one counts make up all of it (null: yes; else what is wrong). News with no words in it
        /// may be counted or not.
        /// </summary>
        public static string Lost(List<string> lines, List<OrderNews.Line> news)
        {
            lines = lines ?? new List<string>();
            int all = news.Count, empty = news.Count(l => string.IsNullOrWhiteSpace(l.Text));
            if (all - empty == 0) return lines.Count <= 1 ? null : lines.Count + " lines for no news";
            List<OrderNews.Group> groups = OrderNews.Together(news), shown = Shown(lines, groups);
            int without = shown.Count(g => g == null), blank = groups.Count(g => Flat(g.Text).Length == 0);   // a line for news with no words in it shows no words
            if (without > 1 + blank || without == 1 && blank == 0 && shown[shown.Count - 1] != null) return without + " lines show none of the news and aren't the last one: " + Short(lines[shown.IndexOf(null)]);
            int told = shown.Where(g => g != null).Sum(g => g.Count);
            if (told > all) return "the lines stand for " + told + " of only " + all;
            if (told >= all - empty && without <= blank) return null;
            string last = lines[lines.Count - 1];
            if (shown[shown.Count - 1] != null)
            {
                // the last line counts the rest, and says that it stands in the conversation's file. Where some of the news is a word this line has too ("more"), it only seemed to show it
                if (last.IndexOf("conversation", StringComparison.OrdinalIgnoreCase) < 0) return all - empty - told + " of " + all + " without a word";
                told -= shown[shown.Count - 1].Count;
            }
            return Enumerable.Range(0, empty + 1).Any(e => Accounts(last, all - e - told)) ? null : "the lines show " + told + " of " + all + ", and the last one doesn't count the other " + (all - told) + ": " + Short(last);
        }

        /// <summary>One of the two real bundles, as my game had it.</summary>
        public static List<OrderNews.Line> Real(string name)
            => JArray.Parse(File.ReadAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Fixtures", "order-news-" + name + ".json"), Encoding.UTF8)).Select(l => new OrderNews.Line
            {
                Hours = (double)l["hours"], Kind = (string)l["kind"], Text = (string)l["text"], Party = (string)l["party"], Place = (string)l["place"]
            }).ToList();
    }

    /// <summary>What the unit does with news handed to it (OrderNews): no game needed.</summary>
    internal sealed class OrderNewsChecks
    {
        private readonly Action<bool, string> _check;
        /// <summary>Only the parts whose name holds one of these words; none: all.</summary>
        public string[] Only = new string[0];

        public OrderNewsChecks(Action<bool, string> check) { _check = check; }

        public void Run()
        {
            int names = 6, lines = 30, mine = 3;
            try { names = OrderNews.MostNames; lines = OrderNews.MostLines; mine = OrderNews.MyLines; } catch (Exception) { /* told by the first part */ }
            try
            {
                Part("the settings", TheSettings);
                Part("what is grave", WhatIsGrave);
                Part("what isn't grave", WhatIsnt);
                Part("the same said once", SameOnce);
                Part("different things apart", Apart);
                Part("the newest numbers", Newest);
                Part("the lords' names", Names);
                Part("grave first", GraveFirst);
                Part("the gravest kind first", GravestFirst);
                Part("a message's lines", MessageLines);
                Part("what I see at one time", ForMe);
                Part("lords a watch follows", Watched);
                Part("the real bundles", RealBundles);
                Part("bundles by chance", ByChance);
                Part("odd words by chance", OddByChance);
            }
            finally { OrderNews.MostNames = names; OrderNews.MostLines = lines; OrderNews.MyLines = mine; }
        }

        private void Part(string name, Action a)
        {
            if (Only.Length > 0 && !Only.Any(name.Contains)) return;
            OrderNews.MostNames = 6;
            OrderNews.MostLines = 30;
            OrderNews.MyLines = 3;
            var clock = Stopwatch.StartNew();
            try { a(); }
            catch (Exception e) { _check(false, "contract OrderNews, " + name + ": ended early: " + e); }
            Console.WriteLine("  (" + name + ": " + clock.ElapsedMilliseconds + " ms)");
        }

        // ---------- the news of these checks ----------

        private static OrderNews.Line L(double hours, string text, string lord = null, string place = null, string kind = "tool") => NewsTexts.Line(hours, text, lord, place, kind);
        private static string H(int i) => NewsTexts.Lord(i);
        private static string T(int i) => NewsTexts.Place(i);
        private static string Z(int i) => NewsTexts.Foe(i);
        /// <summary>Hours after this one: a day of the year with no small number in it that a count could be taken for.</summary>
        private const double Start = 2199763;

        private static OrderNews.Line Small(double hours, int lord, int place) => L(hours, NewsTexts.Waited(H(lord), T(place)), H(lord), T(place));
        private static OrderNews.Line Grave(double hours, int lord, int place) => L(hours, NewsTexts.Besieged(T(place), H(lord)), H(lord), T(place));

        private static string Seen(IEnumerable<OrderNews.Group> groups)
            => string.Join(" / ", groups.Take(5).Select(g => (g.Grave ? "grave, " : "") + g.Count + " at " + (g.Hours - Start).ToString("0.##", CultureInfo.InvariantCulture) + ": " + NewsTexts.Short(g.Text, 130)));

        // ---------- the settings ----------

        private void TheSettings()
        {
            // the numbers they stand at when nobody has touched them are read in the other domain (OrderNewsWay), where nothing of mine has set them before
            OrderNews.MostNames = 2;
            OrderNews.MostLines = 7;
            OrderNews.MyLines = 1;
            List<OrderNews.Line> news = Enumerable.Range(0, 9).Select(i => Small(Start + i, i, i)).Concat(Enumerable.Range(20, 5).Select(i => Small(Start, i, 50))).ToList();
            OrderNews.Group many = OrderNews.Together(news).FirstOrDefault(g => g.Count == 5);
            int named = Enumerable.Range(20, 5).Count(i => NewsTexts.Has(many?.Text, H(i)));
            _check(named == 2 && NewsTexts.Says(many?.Text, 3), "lieutenant.news-names: set to 2, a line of five lords names two and counts the other three (named " + named + ": " + many?.Text + ")");
            List<string> lines = OrderNews.ForLieutenant(news);
            _check(lines.Count == 8, "lieutenant.news-lines: set to 7, a message of ten lines of news shows seven and one that counts the rest (" + lines.Count + " lines)");
            lines = OrderNews.ForMe(Enumerable.Range(0, 5).Select(i => Grave(Start, i, i)));
            _check(lines.Count == 1, "lieutenant.news-my-lines: set to 1, five grave things at one time give me one line (" + lines.Count + ": " + NewsTexts.Few(lines) + ")");
            // the limits the settings may be put to
            OrderNews.MostNames = 1;
            many = OrderNews.Together(news).First(g => g.Count == 5);
            named = Enumerable.Range(20, 5).Count(i => NewsTexts.Has(many.Text, H(i)));
            _check(named == 1 && NewsTexts.Says(many.Text, 4), "lieutenant.news-names: at its lowest, 1, one lord is named and four counted (named " + named + ": " + many.Text + ")");
            OrderNews.MostNames = 40;
            many = OrderNews.Together(Enumerable.Range(0, 41).Select(i => Small(Start, i, 1))).First();
            named = Enumerable.Range(0, 41).Count(i => NewsTexts.Has(many.Text, H(i)));
            _check(named == 40 && NewsTexts.Says(many.Text, 1), "lieutenant.news-names: at its highest, 40, of 41 lords forty are named and one counted (named " + named + ")");
            foreach (int most in new[] { 5, 200 })
            {
                OrderNews.MostLines = most;
                news = Enumerable.Range(0, most + 1).Select(i => Small(Start + i, i, i)).ToList();
                lines = OrderNews.ForLieutenant(news);
                string lost = NewsTexts.Lost(lines, news);
                _check(lines.Count == most + 1 && lost == null, "lieutenant.news-lines: set to " + most + ", " + (most + 1) + " different things give " + most + " lines and the count of the one left (" + lines.Count + " lines; " + (lost ?? "none lost") + ")");
            }
            OrderNews.MyLines = 20;
            lines = OrderNews.ForMe(Enumerable.Range(0, 20).Select(i => Grave(Start, i, i)));
            _check(lines.Count == 20 && Enumerable.Range(0, 20).All(i => lines.Any(l => NewsTexts.Has(l, T(i)))), "lieutenant.news-my-lines: set to 20, twenty grave things at one time are twenty lines (" + lines.Count + ")");
            // whatever stands in them, nothing is lost
            foreach (int odd in new[] { 0, -3, 100000 })
            {
                OrderNews.MostNames = OrderNews.MostLines = OrderNews.MyLines = odd;
                news = Enumerable.Range(0, 60).Select(i => i % 3 == 0 ? Grave(Start + i, i, i) : Small(Start + i, i, i)).ToList();
                string wrong;
                try { wrong = NewsTexts.Lost(OrderNews.ForLieutenant(news), news); }
                catch (Exception e) { wrong = "it ended with " + e.GetType().Name + ": " + e.Message; }
                _check(wrong == null, "lieutenant.news-none-lost: also with the settings at " + odd + " (" + (wrong ?? "all accounted for") + ")");
            }
        }

        // ---------- lieutenant.news-grave ----------

        /// <summary>News I hold to be grave, by the entry's words. All of it is worded as the order library words it.</summary>
        private static readonly (string why, string kind, string text)[] GraveOnes =
        {
            ("a relief for a place we besiege", "tool", NewsTexts.Relief("Nanduhirion")),
            ("a relief for a place we besiege, for which the siege is lifted", "tool", "Stein lifts the siege of Torndal by your bar: the relief that could reach the camp is 140% of your side's 2,310 at the siege, at least 1.2 times it (the lords camped there, or this siege's "
                + "lords within 6 of it if more; those farther off are not counted). He marches into Dale and goes on guard there. Nearest first: Gnasha, strength 511, 9.5 (9.6 by road) away (could be there in about an hour), on the move."),
            ("a storm that waits for a decision", "tool", NewsTexts.Decide("Nanduhirion")),
            ("a storm that waits for a decision, about the lords of other realms", "tool", NewsTexts.DecideOthers("Nanduhirion")),
            ("a storm that is held back", "tool", NewsTexts.Holds("Galenor", "Nanduhirion")),
            ("a place of ours besieged", "tool", NewsTexts.Besieged("Westoft", "Lek")),
            ("a place of ours besieged, its guard inside", "tool", "Westoft is besieged by strength 1,640, with Lek inside: he stands the siege there with the defenders. The enemies in a fight at the camp would be 320% of your side's 512."),
            ("a place of ours besieged, a garrison lord inside", "tool", "Westoft is besieged by Kargoth (strength 1,640); Lek is inside with strength 210."),
            ("a place of ours besieged, its relief still too weak", "tool", "Westoft is now under siege, and Lek is still too weak to attack the siege camp. Strength: our side 512, Lek's own 210, the camp 1,640. Their side, with every enemy who could reach the "
                + "battle in time, is 320% of ours. Lek stays in place until our side is at least 1.5 times their side, and gives up 96 hours from now."),
            ("a lord of ours taken", "order_ended", NewsTexts.Taken("Stein", "Torndal")),
            ("a lord of ours beaten", "order_ended", "The order \"Stein besiege Torndal\" ended: the lord's party is gone."),
            ("a lord of ours dead", "order_ended", "The order \"Stein besiege Torndal\" ended: the lord died."),
            ("an order that failed: a siege broken", "tool", "The siege of Torndal was broken." + NewsTexts.Guards("Stein")),
            ("a fight at our camp, which is struck", "tool", NewsTexts.CampAttacked[0]("Nanduhirion")),
            ("a fight at our camp, the defenders come out", "tool", NewsTexts.CampAttacked[1]("Nanduhirion")),
            ("a fight at our camp, a relief turns the storm into a battle", "tool", NewsTexts.CampAttacked[2]("Nanduhirion")),
            ("a place of ours lost, which its lord guarded", "tool", NewsTexts.Fallen("Westoft", "Lek")),
            ("a place of ours lost, with a garrison lord's order", "tool", "Westoft is lost: it is no longer yours or an ally's, so Lek's garrison there is over." + NewsTexts.Guards("Lek")),
            ("an order that failed: what its lord was to do", "tool", NewsTexts.NotDone("Stein", "raid")),
            ("an order that failed: it was broken off", "tool", "Stein's hunt order was broken off." + NewsTexts.Guards("Stein")),
            ("a place of ours lost, which its lord was to relieve", "tool", "Westoft has fallen: it is no longer ours. Lek's order to relieve it is over." + NewsTexts.Guards("Lek")),
            ("an order that failed: the relief gives up", "tool", "Lek waited 96 hours for enough strength to relieve Westoft, is still too weak, and gives up. Westoft is still under siege. Strength: our side 512, Lek's own 210, the camp 1,640. Their side, with every "
                + "enemy who could reach the battle in time, is 320% of ours. The order to relieve it is over." + NewsTexts.Guards("Lek")),
            ("an order that failed: an army that never formed", "tool", "Stein's army broke up before it formed." + NewsTexts.Guards("Stein")),
            ("an order that failed: the game refused the next one", "order_ended", NewsTexts.NextRefused("Stein", "Torndal")),
            // what the entry's words mean here: a lord others must ride to help is attacked, and an order that ended undone has failed, also for a reason nobody has listed; a recruiting round never has
            ("a lord of ours attacked, to whom others ride", "tool", NewsTexts.Rides("Elbereth", "Kargoth")),
            ("a lord of ours attacked, whom a rider leaves to it", "tool", NewsTexts.TurnsBack("Elbereth", "Kargoth")),
            ("an order that failed: it ended undone, for a reason nobody has listed", "order_ended", "The order \"Stein besiege Torndal\" ended: the road was washed away."),
            ("an order that failed for such a reason, a recruiting round to come after it", "order_ended", "The order \"Stein besiege Torndal, then recruit Dale\" ended: the road was washed away, so its next order does not start."),
            ("an order that failed for such a reason, in its own words", "tool", "Stein's besiege order is over: the road was washed away. Its next order does not start." + NewsTexts.Guards("Stein"))
        };

        /// <summary>News of small matter: the kinds the entry's note names, orders that ended because they were done, and what only sounds grave.</summary>
        private static readonly (string why, string kind, string text)[] SmallOnes =
        {
            ("a lord who has waited", "tool", NewsTexts.Waited("Stein", "Nanduhirion")),
            ("a lord who has waited and goes on with his army", "tool", "Stein waited 48 hours at Dale, and his army goes on with those who came: 5 lords with him counted, 1,210 men, strength 1,340 (2 never came, 1 still marching to join). It now carries out its next order: besiege Torndal."),
            ("a lord who waits for a siege that hasn't begun", "tool", "Westoft is not under siege, so Lek has nothing to relieve yet. Lek stays in place and waits for a siege there, for at most 96 hours."),
            ("a lord who has rested", "tool", NewsTexts.Rested("Stein", "Dale")),
            ("a lord who rests on", "tool", "Stein can march at full pace again at Dale: his wounded (4% of his men) no longer slow him and any slowdown after a battle is over. His ranks are at 71%; he rests on until they reach 95% or 6 days are up, taking recruits only at Dale, shared with every lord there."),
            ("a lord who has long stayed inside", "tool", NewsTexts.Stayed("Stein", "Dale")),
            ("a guard who has long stayed inside", "tool", "Eadgifu has stayed inside Erebor for 16 days on his guard of Westoft, with no siege there and no battle: 60 men, ranks at 9%, wounded 100%. Inside, he takes recruits only at Erebor, shared with every lord there."),
            ("a lord who goes on as ordered to a camp of ours", "tool", "Stein joins your siege camp at Torndal for the storm: the camp's strength is 104% of the 2,310 the game's assault test asks of it now, and his 340 counts from the hour he is in it. He stays in the camp until the siege is over."),
            ("a lord who goes on as ordered, on his watch", "tool", "Stein has taken up the watch at Dale."),
            ("a lord who came where he was sent", "tool", "Stein reached Dale."),
            ("an army that has formed", "tool", "Stein's army has formed at Dale with every lord who was coming: 6 lords, 1,210 men, strength 1,340. It now carries out its next order: besiege Torndal."),
            ("a storm that is no longer held", "tool", "Galenor's storm of Nanduhirion is clear: a storm begun now should last about 41 hours if nobody came, and no enemy lord or army in view, or seen in the last three days, that could reach the camp before then would turn it; those not seen in the last three days are not counted."),
            ("an order done: the place is taken", "tool", "Torndal is taken." + NewsTexts.Guards("Stein", "Torndal")),
            ("an order done: the place its lord harassed is ours now", "tool", "Torndal has fallen to your realm, so Stein's harassing of it is over." + NewsTexts.Guards("Stein")),
            ("an order done, in the fewest words", "tool", "Stein's rest order is over." + NewsTexts.Guards("Stein")),
            ("an order done: he arrived as ordered", "order_arrived", NewsTexts.Arrived("Stein", "Dale")),
            ("an order done: the enemy it was given for is beaten", "tool", "Kargoth is gone (beaten, captured, dead, broken up or no longer at war with you), so Stein's attack is over." + NewsTexts.Guards("Stein")),
            ("an order done: the siege of our place is over", "tool", "The siege of Westoft is over and the place is still ours. Lek's attack on the siege camp, and the order to relieve the place, are over." + NewsTexts.Guards("Lek")),
            ("an order done: food handed over", "order_ended", NewsTexts.Supplied("Thorzag", "Dannenglor")),
            ("an order done: he arrived", "order_ended", "The order \"Bolg goto Orc Keep\" ended: arrived."),
            ("an order done: the ranks are full", "order_ended", "The order \"Radbug recruits\" ended: the ranks are full."),
            ("an order I took back", "order_ended", "The order \"Stein besiege Torndal\" ended: released by you."),
            ("an order replaced by another", "order_ended", "The order \"Stein besiege Torndal\" ended: replaced by a Party AI Controls order of the lieutenant's."),
            ("a recruiting round that has gone on for as long as it may", "tool", "Radbug has recruited for 10 days, the longest his order allows, so it ends: 170 men, ranks at 71%." + NewsTexts.Guards("Radbug")),
            ("a lord who runs out of food, which the entry doesn't name", "tool", NewsTexts.Hungry("Nevig", "Pelan Erui")),
            ("a lord whose food runs low, which the entry doesn't name", "tool", "Stein's food runs low in Dale: it lasts 2 more days. He stays (stay_inside 1)."),
            ("a sale, with prisoners in it", "tool", "Stein cashed in: loot for 1,240 gold and 14 prisoners for 610 at Dale.")
        };

        private void WhatIsGrave()
        {
            foreach ((string why, string kind, string text) in GraveOnes)
                _check(OrderNews.Grave(new OrderNews.Line { Hours = Start, Kind = kind, Text = text, Party = "lord_x_party_1", Place = "town_x" }), "lieutenant.news-grave: grave is " + why + " (" + NewsTexts.Short(text, 130) + ")");
            // a round that ends with its lord is the news of a lord taken or beaten
            foreach (string why in new[] { "the lord was taken prisoner", "the lord's party is gone", "the lord died" })
            {
                List<string> small = NewsTexts.RoundEnded("Radbug", why).Concat(NewsTexts.RoundEndedNoNext("Radbug", why)).Where(t => !OrderNews.Grave(new OrderNews.Line { Hours = Start, Kind = t[0] == 'T' ? "order_ended" : "tool", Text = t, Party = "lord_r_party_1" })).ToList();
                _check(small.Count == 0, "lieutenant.news-grave: a recruiting round that ends because " + why + " is grave, as the news of a lord taken or beaten (" + (small.Count == 0 ? "in all six wordings" : NewsTexts.Few(small)) + ")");
            }
            // one line with two kinds of news in it is as grave as the graver: the round's end isn't, but an order that was to follow and doesn't start has failed
            List<string> skipped = NewsTexts.RoundReasons.SelectMany(why => NewsTexts.RoundEndedNoNext("Radbug", why)).Where(t => !OrderNews.Grave(new OrderNews.Line { Hours = Start, Kind = t[0] == 'T' ? "order_ended" : "tool", Text = t, Party = "lord_r_party_1" })).ToList();
            _check(skipped.Count == 0, "lieutenant.news-grave: a recruiting round that ends, and whose next order does not start, is grave whatever ended it: an order of ours failed (" + (skipped.Count == 0 ? "ten reasons in two wordings" : skipped.Count + " of 20 aren't: " + NewsTexts.Few(skipped, 2)) + ")");
            List<string> without = GraveOnes.Where(g => OrderNews.Grave(new OrderNews.Line { Hours = Start, Kind = g.kind, Text = g.text }) != OrderNews.Grave(new OrderNews.Line { Hours = Start, Kind = g.kind, Text = g.text, Party = "lord_x_party_1", Place = "town_x" })).Select(g => g.why).ToList();
            _check(without.Count == 0, "contract OrderNews.Line: news is as grave without a party and a place, which may both be null (" + (without.Count == 0 ? "all of it" : string.Join("; ", without)) + ")");
            // whose name it is and what numbers it has makes no difference
            var made = new Random(20261230);
            var uneven = new List<string>();
            Func<int, string>[] kinds = { i => NewsTexts.Rides(H(i), Z(i), H(i + 1)), i => NewsTexts.TurnsBack(H(i), Z(i), H(i + 1)), i => NewsTexts.Hungry(H(i), T(i)), i => NewsTexts.Waited(H(i), T(i)), i => NewsTexts.Relief(T(i)), i => NewsTexts.Holds(H(i), T(i)) };
            foreach (Func<int, string> k in kinds)
                if (Enumerable.Range(0, 40).Select(_ => OrderNews.Grave(L(Start, k(made.Next(5000)), H(made.Next(5000))))).Distinct().Count() > 1) uneven.Add(NewsTexts.Short(k(1), 80));
            _check(uneven.Count == 0, "lieutenant.news-grave: the same news is as grave with another lord, enemy or place in it (" + (uneven.Count == 0 ? "in all of six kinds" : string.Join(" / ", uneven)) + ")");
        }

        private void WhatIsnt()
        {
            foreach ((string why, string kind, string text) in SmallOnes)
                _check(!OrderNews.Grave(new OrderNews.Line { Hours = Start, Kind = kind, Text = text, Party = "lord_x_party_1", Place = "town_x" }), "lieutenant.news-grave: not grave is " + why + " (" + NewsTexts.Short(text, 130) + ")");
            // a recruiting round does what it can: no end of one is grave, whatever the reason, also one nobody has listed; but for its lord's own fate (WhatIsGrave)
            foreach (string why in NewsTexts.RoundReasons)
            {
                List<string> grave = NewsTexts.RoundEnded("Radbug", why).Where(t => OrderNews.Grave(new OrderNews.Line { Hours = Start, Kind = t[0] == 'T' ? "order_ended" : "tool", Text = t, Party = "lord_r_party_1" })).ToList();
                _check(grave.Count == 0, "lieutenant.news-grave: no end of a recruiting round is grave: \"" + NewsTexts.Short(why, 90) + "\" (" + (grave.Count == 0 ? "in all four wordings" : NewsTexts.Few(grave)) + ")");
            }
            // it ends as its place comes under siege: that is news of its own
            var dale = new[] { L(Start, "The order \"" + H(1) + " recruits from " + T(1) + " onward, place by place, to 80% of the ranks and then the clan's own troop lines\" ended: " + T(1) + " can no longer give recruits.", H(1), null, "order_ended"), L(Start, NewsTexts.Besieged(T(1), H(2)), H(2), T(1)) };
            List<OrderNews.Group> both = OrderNews.Together(dale);
            List<string> seen = OrderNews.ForMe(dale);
            _check(both.Count == 2 && both[0].Grave && both[0].Text.Contains("besieged") && !both[1].Grave && seen.Count == 1 && seen[0].Contains("besieged"), "lieutenant.news-grave: a round ends in the hour its place is besieged: the siege is grave and I see it, the round's end isn't (" + Seen(both) + ")");
            List<string> shown = OrderNews.ForMe(SmallOnes.Select(s => new OrderNews.Line { Hours = Start, Kind = s.kind, Text = s.text, Party = "lord_x_party_1" }));
            _check(shown != null && shown.Count == 0, "lieutenant.news-for-me: news of nothing but small matter shows me nothing (" + NewsTexts.Few(shown) + ")");
            bool odd;
            try { odd = OrderNews.Grave(new OrderNews.Line { Hours = Start, Kind = "tool", Text = "" }); }
            catch (Exception e) { odd = true; _check(false, "contract OrderNews.Grave: news with no words in it ends with " + e.GetType().Name); }
            _check(!odd, "lieutenant.news-grave: news with no words in it isn't grave");
        }

        // ---------- lieutenant.news-together ----------

        private void One(string what, params OrderNews.Line[] news)
        {
            List<OrderNews.Group> groups = OrderNews.Together(news);
            _check(groups.Count == 1 && groups[0].Count == news.Length, "lieutenant.news-together: one line of " + what + " (" + groups.Count + " lines: " + Seen(groups) + ")");
        }

        private void Two(string what, params OrderNews.Line[] news)
        {
            List<OrderNews.Group> groups = OrderNews.Together(news);
            _check(groups.Count == 2 && groups.Sum(g => g.Count) == news.Length, "lieutenant.news-together: two lines, not one, of " + what + " (" + groups.Count + " lines: " + Seen(groups) + ")");
        }

        private void SameOnce()
        {
            List<OrderNews.Group> none = OrderNews.Together(new OrderNews.Line[0]);
            _check(none != null && none.Count == 0, "contract OrderNews.Together: no news, no line");
            _check((OrderNews.ForLieutenant(new OrderNews.Line[0]) ?? new List<string>()).Count == 0, "contract OrderNews.ForLieutenant: no news, no line, no count of nothing either");
            One("one piece of news", Small(Start, 1, 1));
            One("three lords who waited near one place, other numbers in each",
                L(Start, NewsTexts.Waited(H(1), T(1), "5 of 6"), H(1), T(1)), L(Start + 2, NewsTexts.Waited(H(2), T(1), "4 of 5"), H(2), T(1)), L(Start + 4, NewsTexts.Waited(H(3), T(1), "6 of 6"), H(3), T(1)));
            One("two lords whose names have other lengths and number signs in them", L(Start, NewsTexts.Waited("D\u00e1in II Ironfoot", "Nanduhirion"), "dain", "MM3"), L(Start, NewsTexts.Waited("Lek", "Nanduhirion"), "lek", "MM3"));
            One("one relief warned of twice, other enemies the nearest the second time", L(Start, NewsTexts.Relief(T(1)), H(1), T(1)),
                L(Start + 9, NewsTexts.Relief(T(1), "23,400", "51", "Durza, strength 401, 4.1 (4.4 by road) away (could be there in about an hour), on the move; Snagash, strength 391, 5.2 (5.3 by road) away (could be there in about 2 hours), besieging Dale; and 49 more (strength 20,118)"), H(2), T(1)));
            One("a storm two lords ask me to decide on", L(Start, NewsTexts.Decide(T(1), "175"), H(1), T(1)), L(Start + 9, NewsTexts.Decide(T(1), "195"), H(2), T(1)));
            One("riders to one fight, one an hour off, one five hours", L(Start, NewsTexts.Rides(H(1), Z(1), there: "an hour"), H(1), T(1)), L(Start, NewsTexts.Rides(H(2), Z(1), there: "5 hours"), H(2), T(1)));
            One("riders to one fight whose own orders are for different places: the fight is the place that counts", L(Start, NewsTexts.Rides(H(1), Z(1)), H(1), T(1)), L(Start, NewsTexts.Rides(H(2), Z(1)), H(2), T(2)), L(Start + 1, NewsTexts.Rides(H(3), Z(1)), H(3)));
            One("the same of one place, its id missing beside one of them", L(Start, NewsTexts.Relief(T(1)), H(1), T(1)), L(Start + 1, NewsTexts.Relief(T(1), "20,300"), H(2)));
            One("a camp attacked, which three of its lords tell", L(Start, NewsTexts.CampAttacked[0](T(1)), H(1), T(1)), L(Start, NewsTexts.CampAttacked[0](T(1)), H(2), T(1)), L(Start + 1, NewsTexts.CampAttacked[0](T(1)).Replace("12 more", "15 more"), H(3), T(1)));
            One("two lords taken at one place, both on their siege of it", L(Start, NewsTexts.Taken(H(1), T(1)), H(1), kind: "order_ended"), L(Start + 1, NewsTexts.Taken(H(2), T(1)), H(2), kind: "order_ended"));
            One("one lord's news, told again days later with other numbers", L(Start, NewsTexts.Stayed(H(1), T(1), "373"), H(1), T(1)), L(Start + 90, NewsTexts.Stayed(H(1), T(1), "41"), H(1), T(1)));
            One("a food store that lasts one more day, then two", L(Start, H(1) + "'s food runs low in " + T(1) + ": it lasts 2 more days. He stays (stay_inside 1).", H(1), T(1)), L(Start + 1, H(2) + "'s food runs low in " + T(1) + ": it lasts 1 more day. He stays (stay_inside 1).", H(2), T(1)));
            One("lords whose names are parts of each other", L(Start, NewsTexts.Waited("Val", T(1)), "val", T(1)), L(Start, NewsTexts.Waited("Valdis", T(1)), "valdis", T(1)), L(Start, NewsTexts.Waited("Valdis Val", T(1)), "valdisval", T(1)));
        }

        private void Apart()
        {
            Two("lords who waited near two places", Small(Start, 1, 1), Small(Start, 2, 2));
            Two("the same at two places, told by one lord", L(Start, NewsTexts.Relief(T(1)), H(1), T(1)), L(Start + 1, NewsTexts.Relief(T(2)), H(1), T(2)));
            Two("the same at two places, their ids missing", L(Start, NewsTexts.Besieged(T(1), H(1)), H(1)), L(Start, NewsTexts.Besieged(T(2), H(1)), H(1)));
            Two("the same at two places, one's name part of the other's", L(Start, NewsTexts.Waited(H(1), "Moria"), H(1), "M1"), L(Start, NewsTexts.Waited(H(2), "Eastern Moria"), H(2), "M2"));
            Two("the same at two places, one's name part of the other's, their ids missing", L(Start, NewsTexts.Relief("Moria"), H(1)), L(Start, NewsTexts.Relief("Eastern Moria"), H(2)));
            Two("different things said of one place", L(Start, NewsTexts.Relief(T(1)), H(1), T(1)), L(Start, NewsTexts.Waited(H(1), T(1)), H(1), T(1)));
            Two("two grave things said of one place", L(Start, NewsTexts.Relief(T(1)), H(1), T(1)), L(Start, NewsTexts.Holds(H(1), T(1)), H(1), T(1)));
            Two("lords taken at one place, one on his siege of it, one on his way there with food", L(Start, NewsTexts.Taken(H(1), T(1)), H(1), kind: "order_ended"), L(Start, NewsTexts.Taken(H(2), T(1), "supply"), H(2), kind: "order_ended"));
            Two("a siege and a raid that could not be carried out at one place", L(Start, NewsTexts.NotDone(H(1), "besiege"), H(1), T(1)), L(Start, NewsTexts.NotDone(H(2), "raid"), H(2), T(1)));
            Two("one place besieged by one enemy, later by another", L(Start, T(1) + " is besieged by " + Z(1) + " (strength 1,640); " + H(1) + " is inside with strength 210.", H(1), T(1)), L(Start + 50, T(1) + " is besieged by " + Z(2) + " (strength 980); " + H(2) + " is inside with strength 240.", H(2), T(1)));
            Two("the two questions on one storm, about the lords of its realm and those of other realms", L(Start, NewsTexts.Decide(T(1)), H(1), T(1)), L(Start, NewsTexts.DecideOthers(T(1)), H(1), T(1)));
            Two("fights with two enemies", L(Start, NewsTexts.Rides(H(1), Z(1)), H(1), T(1)), L(Start, NewsTexts.Rides(H(2), Z(2), H(9)), H(2), T(1)));
            Two("riders to a fight and those who turn back from it", L(Start, NewsTexts.Rides(H(1), Z(1)), H(1), T(1)), L(Start + 1, NewsTexts.TurnsBack(H(1), Z(1)), H(1), T(1)));
            Two("an order done and one that failed at one place", L(Start, NewsTexts.Supplied(H(1), T(1)), H(1), kind: "order_ended"), L(Start, NewsTexts.Taken(H(1), T(1)), H(1), kind: "order_ended"));
            // whatever is drawn together, a grave thing never hides in a line of small matter, nor the other way round
            List<OrderNews.Line> mixed = GraveOnes.Concat(SmallOnes).Select((n, i) => new OrderNews.Line { Hours = Start + i, Kind = n.kind, Text = n.text, Party = "lord_" + i + "_party_1", Place = "town_one" }).ToList();
            List<OrderNews.Group> groups = OrderNews.Together(mixed);
            int grave = mixed.Count(OrderNews.Grave), told = groups.Where(g => g.Grave).Sum(g => g.Count);
            _check(grave == told && groups.Sum(g => g.Count) == mixed.Count, "contract OrderNews.Group: the grave lines hold the grave news and nothing else, also with one place's id beside all of it (" + grave + " pieces are grave, the grave lines stand for " + told + ")");
        }

        private void Newest()
        {
            var news = new[]
            {
                L(Start + 5, NewsTexts.Holds(H(1), T(1), "51,870", "161"), H(1), T(1)), L(Start + 29, NewsTexts.Holds(H(2), T(1), "70,447", "197"), H(2), T(1)), L(Start + 14, NewsTexts.Holds(H(3), T(1), "63,215", "178"), H(3), T(1))
            };
            foreach ((string how, int[] order) in new[] { ("as they came", new[] { 0, 2, 1 }), ("in the wrong order", new[] { 1, 0, 2 }), ("the newest in the middle", new[] { 0, 1, 2 }) })
            {
                OrderNews.Group g = OrderNews.Together(order.Select(i => news[i])).First();
                List<string> has = NewsTexts.Numbers(g.Text);
                _check(has.Contains("70447") && has.Contains("197"), "lieutenant.news-together: a line has the newest numbers, 70,447 and 197 hours, " + how + " (" + NewsTexts.Short(g.Text, 400) + ")");
                _check(!has.Any(n => n == "51870" || n == "63215" || n == "161" || n == "178"), "lieutenant.news-together: and not the older ones, " + how + " (" + string.Join(", ", has) + ")");
                _check(Math.Abs(g.Hours - (Start + 29)) < 1e-6, "lieutenant.news-together: and the newest hour, " + how + " (" + (g.Hours - Start) + " after the start, the newest is 29)");
            }
            // the place it is about stands in it, and when it was
            string line = OrderNews.ForLieutenant(new[] { news[1] }).First(), day = Text.When(Start + 29).Split(',')[0];
            _check(NewsTexts.Has(line, T(1)), "lieutenant.news-together: a line names the place it is about (" + NewsTexts.Short(line) + ")");
            _check(NewsTexts.Has(line, day), "lieutenant.news-together: a line of the message has its hour, so the day it was, " + day + " (" + NewsTexts.Short(line) + ")");
            string relief = OrderNews.Together(new[] { L(Start, NewsTexts.Relief(T(1), "23,400", "51"), H(1), T(1)), L(Start + 30, NewsTexts.Relief(T(1)), H(1), T(1)) }).First().Text;
            _check(new[] { "42", "19156", "18225" }.All(NewsTexts.Numbers(relief).Contains) && !NewsTexts.Numbers(relief).Contains("23400"),
                   "lieutenant.news-together: a relief that has shrunk is told as it is now: 42 lords, 19,156 against our 18,225 (" + NewsTexts.Short(relief) + ")");
        }

        private void Names()
        {
            OrderNews.Line Said(int kind, int lord, double hours)
            {
                string h = H(lord), t = T(700 + kind);
                switch (kind)
                {
                    case 0: return L(hours, NewsTexts.Waited(h, t), h, t);
                    case 1: return L(hours, NewsTexts.Stayed(h, t), h, t);
                    case 2: return L(hours, NewsTexts.Rides(h, Z(7)), h, t);
                    case 3: return L(hours, NewsTexts.TurnsBack(h, Z(7)), h, t);
                    case 4: return L(hours, NewsTexts.Holds(h, t), h, t);
                    case 5: return L(hours, NewsTexts.Besieged(t, h), h, t);
                    case 6: return L(hours, NewsTexts.Rested(h, t), h, t);
                    default: return L(hours, NewsTexts.Taken(h, t), h, null, "order_ended");
                }
            }
            string[] kinds = { "lords who waited", "lords who stayed inside", "riders to a fight", "riders who turn back", "lords who hold a storm", "lords near a besieged place", "lords who rested", "lords taken prisoner" };
            for (int k = 0; k < kinds.Length; k++)
                foreach (int lords in new[] { 1, 6, 7, 23 })
                {
                    OrderNews.Group g = OrderNews.Together(Enumerable.Range(100, lords).Select(i => Said(k, i, Start + i % 5))).First();
                    int named = Enumerable.Range(100, lords).Count(i => NewsTexts.Has(g.Text, H(i))), most = Math.Min(6, lords);
                    _check(named == most, "lieutenant.news-names: of " + lords + " " + kinds[k] + " a line names " + most + " (" + named + ": " + NewsTexts.Short(g.Text, 260) + ")");
                    if (lords > 6) _check(NewsTexts.Says(g.Text, lords - 6), "lieutenant.news-together: and counts the other " + (lords - 6) + " (" + NewsTexts.Short(g.Text, 260) + ")");
                    if (lords <= 6) _check(g.Lords != null && g.Lords.OrderBy(x => x).SequenceEqual(Enumerable.Range(100, lords).Select(H).OrderBy(x => x)), "contract OrderNews.Group: Lords are the " + lords + " " + kinds[k] + " (" + string.Join(", ", g.Lords ?? new List<string>()) + ")");
                    else _check(g.Lords != null && g.Lords.Count >= 6 && g.Lords.Distinct().Count() == g.Lords.Count && g.Lords.All(Enumerable.Range(100, lords).Select(H).Contains), "contract OrderNews.Group: Lords are lords of these " + lords + ", each once (" + string.Join(", ", g.Lords ?? new List<string>()) + ")");
                }
            // one lord several times is one lord, and the count is of lords, not of news
            OrderNews.Group again = OrderNews.Together(Enumerable.Range(0, 12).Select(i => Said(0, 100 + i % 3, Start + i))).First();
            int said = Enumerable.Range(100, 3).Sum(i => Regex.Matches(again.Text, H(i)).Count);   // the newest one's own words may have his name beside the list
            _check(again.Count == 12 && Enumerable.Range(100, 3).All(i => NewsTexts.Has(again.Text, H(i))) && said <= 4, "lieutenant.news-together: three lords with four pieces of news each are three names, not twelve, and the line stands for all twelve pieces (" + again.Count + ": " + again.Text + ")");
            again = OrderNews.Together(Enumerable.Range(0, 27).Select(i => Said(0, 100 + i % 9, Start + i))).First();
            _check(again.Count == 27 && NewsTexts.Says(again.Text, 3) && Enumerable.Range(100, 9).Count(i => NewsTexts.Has(again.Text, H(i))) == 6, "lieutenant.news-together: nine lords with three pieces each: six named and the other three counted, not the pieces (" + again.Count + ": " + again.Text + ")");
            // a lord is known by his name in the text, also where a piece comes without his party
            OrderNews.Line NoParty(OrderNews.Line l) { l.Party = null; return l; }
            again = OrderNews.Together(Enumerable.Range(0, 5).Select(i => i % 2 == 0 ? NoParty(Said(0, 100, Start + i)) : Said(0, 100, Start + i))).First();
            _check(again.Count == 5 && (again.Lords == null || again.Lords.Distinct().Count() <= 1) && !NewsTexts.Says(again.Text, 3) && !NewsTexts.Says(again.Text, 4), "lieutenant.news-names: one lord with five pieces, three of them without his party, is one lord, not four ("
                   + string.Join(", ", again.Lords ?? new List<string>()) + ": " + again.Text + ")");
            again = OrderNews.Together(Enumerable.Range(0, 19).Select(i => i % 5 == 3 ? NoParty(Said(0, 100 + i % 8, Start + i)) : Said(0, 100 + i % 8, Start + i))).First();
            _check(again.Count == 19 && NewsTexts.Says(again.Text, 2) && Enumerable.Range(100, 8).Count(i => NewsTexts.Has(again.Text, H(i))) == 6, "lieutenant.news-names: eight lords with nineteen pieces, some without their party: six named, two counted (" + again.Text + ")");
            // names that are parts of others
            foreach (string[] four in new[] { new[] { "Val", "Valdis", "Lek", "Lekka" }, new[] { "Valdis", "Val", "Lekka", "Lek" } })
            {
                again = OrderNews.Together(four.Select((n, i) => L(Start + i, NewsTexts.Waited(n, T(3)), n, T(3)))).First();
                _check(four.All(n => Regex.IsMatch(again.Text, @"\b" + n + @"\b")), "lieutenant.news-together: lords whose names are parts of others are each named, whoever comes first (" + again.Text + ")");
            }
            // the lords not known: the news of a relief names none of ours
            List<OrderNews.Group> relief = OrderNews.Together(Enumerable.Range(0, 35).Select(i => L(Start, NewsTexts.Relief(T(1)), i % 2 == 0 ? H(i) : null, T(1))));
            _check(relief.Count == 1 && relief[0].Count == 35, "lieutenant.news-together: news that names no lord of ours, from 35 parties, some not known, is one line for 35 (" + Seen(relief) + ")");
        }

        private void GraveFirst()
        {
            var made = new Random(7);
            List<OrderNews.Line> news = Enumerable.Range(0, 24).Select(i => i % 3 == 0 ? Grave(Start + i, i, i) : Small(Start + i, i, i)).OrderBy(_ => made.Next()).ToList();
            List<OrderNews.Group> groups = OrderNews.Together(news);
            _check(groups.Count == 24 && groups.Take(8).All(g => g.Grave) && groups.Skip(8).All(g => !g.Grave), "contract OrderNews.Together: the grave ones first (" + string.Concat(groups.Select(g => g.Grave ? "G" : "s")) + ")");
            _check(groups.Take(8).Zip(groups.Skip(1).Take(7), (a, b) => a.Hours > b.Hours).All(x => x) && groups.Skip(8).Zip(groups.Skip(9), (a, b) => a.Hours > b.Hours).All(x => x),
                   "contract OrderNews.Together: then the newest first (" + string.Join(" ", groups.Select(g => g.Hours - Start)) + ")");
            // the oldest news of all is still the first line when it alone is grave
            news = new[] { Grave(Start, 1, 1) }.Concat(Enumerable.Range(2, 500).Select(i => Small(Start + i, i, i))).ToList();
            List<string> lines = OrderNews.ForLieutenant(news);
            _check(lines.Count > 0 && NewsTexts.Has(lines[0], T(1)), "lieutenant.news-none-lost: the gravest first: one grave thing leads 500 newer ones of small matter (" + NewsTexts.Few(lines, 2) + ")");
            // the order the news is handed over in makes no difference
            var one = new List<string>();
            for (int i = 0; i < 6; i++) one.Add(string.Join("\n", OrderNews.ForLieutenant(news.OrderBy(_ => made.Next()))));
            _check(one.Distinct().Count() == 1, "lieutenant.news-beyond: the same message whatever order its news is handed over in, each at an hour of its own (" + one.Distinct().Count() + " different ones of 6)");
        }

        /// <summary>One piece of each grave kind in the entry's order, the gravest first; at a place of its own, or against an enemy of its own.</summary>
        private static readonly (string kind, int rank, Func<string, string, string, string> say, string how)[] Kinds =
        {
            ("a relief", 1, (h, t, z) => NewsTexts.Relief(t), "tool"), ("a camp of ours struck", 1, (h, t, z) => NewsTexts.CampAttacked[0](t), "tool"), ("a camp of ours, the defenders out", 1, (h, t, z) => NewsTexts.CampAttacked[1](t), "tool"),
            ("a camp of ours, the storm a battle", 1, (h, t, z) => NewsTexts.CampAttacked[2](t), "tool"), ("a storm held back", 2, (h, t, z) => NewsTexts.Holds(h, t), "tool"),
            ("a storm to decide on", 2, (h, t, z) => NewsTexts.Decide(t), "tool"), ("a place besieged", 3, (h, t, z) => NewsTexts.Besieged(t, h), "tool"), ("a place lost", 3, (h, t, z) => NewsTexts.Fallen(t, h), "tool"),
            ("a lost place its lord was to relieve", 3, (h, t, z) => t + " has fallen: it is no longer ours. " + h + "'s order to relieve it is over." + NewsTexts.Guards(h), "tool"),
            ("a lord attacked", 4, (h, t, z) => NewsTexts.Rides(h, z), "tool"), ("a lord taken", 4, (h, t, z) => NewsTexts.Taken(h, t), "order_ended"),
            ("a lord taken on his recruiting round", 4, (h, t, z) => "The order \"" + h + " recruits from " + t + " onward, place by place, to 80% of the ranks and then the clan's own troop lines\" ended: the lord was taken prisoner.", "order_ended"),
            ("an order refused", 5, (h, t, z) => NewsTexts.NextRefused(h, t), "order_ended")
        };

        private void GravestFirst()
        {
            // each beside each less grave one, which is the newer
            foreach ((string kind, int rank, Func<string, string, string, string> say, string how) in Kinds)
            {
                var wrong = new List<string>();
                foreach (var other in Kinds.Where(k => k.rank > rank))
                {
                    var news = new[] { L(Start + 90, other.say(H(2), T(2), Z(2)), H(2), T(2), other.how), L(Start, say(H(1), T(1), Z(1)), H(1), T(1), how) };
                    string first = OrderNews.Together(news).First().Text;
                    if (!NewsTexts.Has(first, T(1)) && !NewsTexts.Has(first, Z(1))) wrong.Add(other.kind);
                }
                if (Kinds.Any(k => k.rank > rank)) _check(wrong.Count == 0, "lieutenant.news-grave: " + kind + " comes before every less grave kind, though that is the newer (" + (wrong.Count == 0 ? "before " + Kinds.Count(k => k.rank > rank) : "not before " + string.Join(", ", wrong)) + ")");
                // of the same kind the newer first
                wrong.Clear();
                foreach (var other in Kinds.Where(k => k.rank == rank))
                {
                    var news = new[] { L(Start, other.say(H(2), T(2), Z(2)), H(2), T(2), other.how), L(Start + 90, say(H(1), T(1), Z(1)), H(1), T(1), how) };
                    string first = OrderNews.Together(news).First().Text;
                    if (!NewsTexts.Has(first, T(1)) && !NewsTexts.Has(first, Z(1))) wrong.Add(other.kind);
                }
                _check(wrong.Count == 0, "contract OrderNews.Together: of the same kind the newest first: " + kind + " before an older one as grave (" + (wrong.Count == 0 ? "right" : "not before " + string.Join(", ", wrong)) + ")");
            }
            // three of each kind, the gravest the oldest, and some small matter that is newer than all: the message, what I see, a watch's news
            var all = new List<OrderNews.Line>();
            for (int k = 0; k < Kinds.Length; k++)
                for (int i = 0; i < 3; i++) { int at = 10 + k * 3 + i; all.Add(L(Start + k * 10 + i, Kinds[k].say(H(at), T(at), Z(at)), H(at), T(at), Kinds[k].how)); }
            all.AddRange(Enumerable.Range(60, 5).Select(i => Small(Start + 500, i, i)));
            int RankIn(string line) => Enumerable.Range(0, Kinds.Length * 3).Where(i => NewsTexts.Has(line, T(10 + i)) || NewsTexts.Has(line, Z(10 + i))).Select(i => Kinds[i / 3].rank).DefaultIfEmpty(9).First();
            List<int> ranks = OrderNews.ForLieutenant(all).Select(RankIn).ToList();
            int grave = Kinds.Length * 3;
            _check(ranks.Count == grave + 5 && ranks.SequenceEqual(ranks.OrderBy(x => x)) && ranks.Take(grave).All(x => x < 9), "lieutenant.news-grave: a message has its grave lines in the entry's order (" + string.Join(" ", ranks) + ")");
            List<string> mine = OrderNews.ForMe(all);
            _check(mine.Count <= 3 && mine.Count > 0 && RankIn(mine[0]) == 1 && mine.All(l => RankIn(l) == 1 || RankIn(l) == 9), "lieutenant.news-grave: of " + grave + " grave things I see the gravest, the reliefs and fights at our camps, though all others are newer (" + NewsTexts.Few(mine) + ")");
            // the same at hours that say nothing of how grave it is
            ranks = OrderNews.Watched(all.Select((l, i) => W("east_guard", new OrderNews.Line { Hours = Start + i * 17 % 41, Kind = l.Kind, Text = l.Text, Party = l.Party, Place = l.Place }))).Select(RankIn).ToList();
            _check(ranks.Count >= grave && ranks.SequenceEqual(ranks.OrderBy(x => x)) && ranks.Take(grave).All(x => x < 9), "lieutenant.news-watched: a watch's news comes in the same order (" + string.Join(" ", ranks) + ")");
        }

        // ---------- lieutenant.news-beyond and .news-none-lost: the lines of a message ----------

        private void MessageLines()
        {
            foreach (int things in new[] { 1, 29, 30, 31, 32, 300 })
            {
                List<OrderNews.Line> news = Enumerable.Range(0, things).Select(i => Small(Start + i, i, i)).ToList();
                List<string> lines = OrderNews.ForLieutenant(news);
                int want = things <= 30 ? things : 31;
                _check(lines.Count == want, "lieutenant.news-beyond: " + things + " different things of small matter are " + (things <= 30 ? things + " lines and no count" : "30 lines and one that counts the rest") + " (" + lines.Count + ")");
                List<int> shown = Enumerable.Range(0, things).Where(i => lines.Take(Math.Min(30, things)).Any(l => NewsTexts.Has(l, T(i)))).ToList();
                _check(shown.SequenceEqual(Enumerable.Range(Math.Max(0, things - 30), Math.Min(30, things))), "lieutenant.news-beyond: shown are the newest (" + shown.Count + " of " + things + ", from the " + (shown.Count == 0 ? "?" : shown[0].ToString()) + "th on)");
                if (things <= 30) continue;
                string last = lines[lines.Count - 1];
                _check(NewsTexts.Says(last, things - 30), "lieutenant.news-beyond: the last line says how many more there were: " + (things - 30) + " (" + last + ")");
                _check(last.IndexOf("conversation", StringComparison.OrdinalIgnoreCase) >= 0, "lieutenant.news-beyond: and that all of them stand in the conversation's file (" + last + ")");
            }
            // of which kind: what isn't shown is twenty lords who waited near one place and fifteen orders to bring food to another that ended
            List<OrderNews.Line> two = Enumerable.Range(0, 30).Select(i => L(Start + 100 + i, NewsTexts.Rested(H(i), T(i)), H(i), T(i))).ToList();
            two.AddRange(Enumerable.Range(40, 20).Select(i => L(Start, NewsTexts.Waited(H(i), T(90)), H(i), T(90))));
            two.AddRange(Enumerable.Range(70, 15).Select(i => L(Start, NewsTexts.Supplied(H(i), T(91)), H(i), null, "order_ended")));
            string count = OrderNews.ForLieutenant(two).Last();
            _check(NewsTexts.Says(count, 20) && NewsTexts.Says(count, 15), "lieutenant.news-beyond: how many more there were of which kind: 20 of the one and 15 of the other, in pieces of news, not in lines (" + count + ")");
            // very many kinds of it: the line is long, and what it says of each kind still makes up the whole
            two = Enumerable.Range(0, 30).Select(i => L(Start + 100 + i, NewsTexts.Rested(H(i), T(i)), H(i), T(i))).ToList();
            string[] orders = { "supply", "goto", "patrol", "screen", "shadow", "follow", "sell", "watch", "rest", "gather" };
            for (int k = 0; k < orders.Length; k++)
                for (int i = 0; i < 11 + k; i++) two.Add(L(Start, "The order \"" + H(300 + k * 30 + i) + " " + orders[k] + " " + T(80 + k) + "\" ended: arrived.", H(300 + k * 30 + i), null, "order_ended"));
            two.AddRange(Enumerable.Range(700, 21).Select(i => L(Start, NewsTexts.Waited(H(i), T(95)), H(i), T(95))));
            two.AddRange(Enumerable.Range(730, 22).Select(i => L(Start, NewsTexts.Stayed(H(i), T(96)), H(i), T(96))));
            two.AddRange(Enumerable.Range(760, 23).Select(i => L(Start, NewsTexts.Hungry(H(i), T(97)), H(i), T(97))));
            int hidden = two.Count - 30;
            count = OrderNews.ForLieutenant(two).Last();
            List<string> parts = NewsTexts.Numbers(count);
            bool whole = parts.Remove(hidden.ToString(CultureInfo.InvariantCulture));
            _check(NewsTexts.Accounts(string.Join(" ; ", parts), hidden) && count.IndexOf("conversation", StringComparison.OrdinalIgnoreCase) >= 0, "lieutenant.news-beyond: " + hidden + " pieces of many kinds: what the last line says of each kind makes up all of them, and it still says where they stand, however long it gets ("
                   + (whole ? "" : "the whole isn't named; ") + NewsTexts.Short(count, 900) + ")");
            // grave news is never cut, and takes no line from the rest
            foreach (int grave in new[] { 30, 31, 200 })
            {
                List<OrderNews.Line> news = Enumerable.Range(0, grave).Select(i => Grave(Start + i, i, i)).Concat(Enumerable.Range(1000, 45).Select(i => Small(Start + i, i, i))).ToList();
                List<string> lines = OrderNews.ForLieutenant(news);
                int first = lines.TakeWhile(l => Enumerable.Range(0, grave).Any(i => NewsTexts.Has(l, T(i)))).Count();
                _check(first == grave && Enumerable.Range(0, grave).All(i => lines.Any(l => NewsTexts.Has(l, T(i)))), "lieutenant.news-beyond: " + grave + " grave things are all shown, before all else (" + first + " lead, " + lines.Count + " lines)");
                _check(lines.Count == grave + 31 && NewsTexts.Says(lines.Last(), 15), "lieutenant.news-lines: grave lines don't count: 30 more of the rest beside them, and the 15 left counted (" + lines.Count + " lines; " + lines.Last() + ")");
            }
            List<string> only = OrderNews.ForLieutenant(Enumerable.Range(0, 200).Select(i => Grave(Start + i, i, i)));
            _check(only.Count == 200, "lieutenant.news-beyond: 200 grave things alone are 200 lines and no count (" + only.Count + ")");
            // one line may stand for a great many
            List<OrderNews.Line> crowd = Enumerable.Range(0, 3000).Select(i => Small(Start + i / 100.0, i, 5)).ToList();
            List<string> one = OrderNews.ForLieutenant(crowd);
            _check(one.Count == 1 && NewsTexts.Lost(one, crowd) == null && NewsTexts.Says(one[0], 2994), "lieutenant.news-together: 3,000 lords who waited near one place are one line that names six and counts 2,994 (" + one.Count + " lines: " + NewsTexts.Few(one, 1) + ")");
        }

        // ---------- lieutenant.news-for-me ----------

        /// <summary>What I am shown at one time of grave news of so many places (each of so many lords), beside some small matter, spread over so many hours: what is wrong with it (null: nothing).</summary>
        private static string Mine(int places, int each, int small, out List<string> lines, int hours = 0)
        {
            double Of(int i) => hours == 0 ? Start : Start + i % hours;
            List<OrderNews.Line> news = Enumerable.Range(0, small).Select(i => Small(Of(i), 5000 + i, 5000 + i)).Concat(Enumerable.Range(0, places).SelectMany(p => Enumerable.Range(0, each).Select(i => Grave(Of(p + i), p * each + i, p)))).ToList();
            List<string> shown = lines = OrderNews.ForMe(news) ?? new List<string>();
            int most = OrderNews.MyLines, named = Enumerable.Range(0, places).Count(p => shown.Any(l => NewsTexts.Has(l, T(p)))), left = places - named;
            if (Enumerable.Range(0, small).Any(i => shown.Any(l => NewsTexts.Has(l, T(5000 + i))))) return "small matter among it";
            if (shown.Count > most) return shown.Count + " lines";
            if (places <= most) return named == places && shown.Count == places ? null : named + " of " + places + " places in " + shown.Count + " lines";
            if (shown.Count == 0) return "nothing at all";
            if (left == 0) return null;   // all named in fewer lines
            return NewsTexts.Says(shown.Last(), left) || NewsTexts.Says(shown.Last(), left * each) ? null : "the last line doesn't say that there are " + left + " more";
        }

        private void ForMe()
        {
            foreach ((int places, int each, int small) in new[] { (1, 1, 0), (1, 35, 5), (2, 1, 40), (3, 1, 0), (3, 4, 40), (4, 1, 0), (4, 3, 40), (5, 1, 0), (23, 1, 3), (200, 2, 300) })
            {
                string wrong = Mine(places, each, small, out List<string> lines);
                _check(wrong == null, "lieutenant.news-for-me: at one time, " + places + " places of ours besieged" + (each > 1 ? ", each told by " + each + " lords," : "") + (small > 0 ? " and " + small + " small things" : "") + " shows me the grave kind only, drawn together, in at most three lines, "
                       + "the last saying how many more there are (" + (wrong ?? "right") + ": " + NewsTexts.Few(lines) + ")");
            }
            // on fast-forward the news of many hours comes at one time: the limit is for all of it
            foreach ((int places, int hours) in new[] { (3, 40), (4, 40), (30, 10), (60, 72) })
            {
                string wrong = Mine(places, 2, 20, out List<string> lines, hours);
                _check(wrong == null, "lieutenant.news-my-lines: " + places + " grave things of " + hours + " hours that come at one time are at most three lines, not three of each hour (" + (wrong ?? "right") + ": " + lines.Count + " lines, " + NewsTexts.Few(lines, 3) + ")");
            }
            foreach (int most in new[] { 2, 5, 20 })
            {
                OrderNews.MyLines = most;
                string at = Mine(most, 1, 2, out _), over = Mine(most + 1, 1, 2, out List<string> lines);
                _check(at == null && over == null, "lieutenant.news-my-lines: set to " + most + ", " + most + " grave things are as many lines and one more is counted (" + (at ?? over ?? "right") + ": " + NewsTexts.Few(lines, 2) + ")");
            }
            OrderNews.MyLines = 3;
            List<string> shown = OrderNews.ForMe(new[] { L(Start, NewsTexts.Holds(H(1), T(1)), H(1), T(1)) });
            _check(shown.Count == 1 && NewsTexts.Has(shown[0], T(1)) && NewsTexts.Numbers(shown[0]).Contains("70447"), "lieutenant.news-for-me: what I am shown says where it is and has its numbers (" + NewsTexts.Few(shown) + ")");
            _check((OrderNews.ForMe(new OrderNews.Line[0]) ?? new List<string>()).Count == 0, "contract OrderNews.ForMe: empty when there is no news");
        }

        // ---------- lieutenant.news-watched ----------

        private static KeyValuePair<string, OrderNews.Line> W(string watch, OrderNews.Line line) => new KeyValuePair<string, OrderNews.Line>(watch, line);

        /// <summary>Each of these pieces is about a place of its own: those whose place stands in no line must be counted in the last one (null: they are).</summary>
        private static string Uncounted(List<string> lines, int things, Func<int, string> place)
        {
            int left = Enumerable.Range(0, things).Count(i => !lines.Any(l => NewsTexts.Has(l, place(i))));
            return left == 0 || lines.Count > 0 && NewsTexts.Accounts(lines[lines.Count - 1], left) ? null : left + " of " + things + " neither shown nor counted";
        }

        private void Watched()
        {
            _check((OrderNews.Watched(new KeyValuePair<string, OrderNews.Line>[0]) ?? new List<string>()).Count == 0, "contract OrderNews.Watched: no news, no line");
            List<string> lines = OrderNews.Watched(new[] { W("east_guard", Small(Start, 1, 1)) });
            _check(lines.Count == 1 && NewsTexts.Has(lines[0], "east_guard") && NewsTexts.Has(lines[0], T(1)) && NewsTexts.Has(lines[0], H(1)), "contract OrderNews.Watched: one piece of news is one line with its watch, its lord and its place (" + NewsTexts.Few(lines) + ")");
            lines = OrderNews.Watched(Enumerable.Range(0, 5).Select(i => W("east_guard", Small(Start + i, i, 1))));
            _check(lines.Count == 1 && Enumerable.Range(0, 5).All(i => NewsTexts.Has(lines[0], H(i))), "lieutenant.news-watched: five followed lords who say the same of one place are one line (" + NewsTexts.Few(lines) + ")");
            foreach (int things in new[] { 4, 5, 9, 60, 3000 })
            {
                // the grave one comes in the middle, neither the oldest nor the newest
                List<KeyValuePair<string, OrderNews.Line>> news = Enumerable.Range(0, things).Select(i => W("east_guard", i == things / 2 ? Grave(Start + i, i, i) : L(Start + i, NewsTexts.Waited(H(i), T(i), "35 of 36"), H(i), T(i)))).ToList();
                lines = OrderNews.Watched(news);
                string wrong = Uncounted(lines, things, T);
                _check(wrong == null, "lieutenant.news-watched: of " + things + " different things none is dropped without a word: what isn't shown line by line is counted (" + (wrong ?? lines.Count + " lines") + "; the last: " + NewsTexts.Short(lines.LastOrDefault()) + ")");
                _check(lines.Count > 0 && NewsTexts.Has(lines[0], T(things / 2)), "lieutenant.news-watched: the gravest first, though it came in the middle of the " + things + " (" + NewsTexts.Short(lines.FirstOrDefault()) + ")");
            }
            // every grave thing is shown, however many
            lines = OrderNews.Watched(Enumerable.Range(0, 80).Select(i => W("east_guard", i % 2 == 0 ? Grave(Start + i, i, i) : Small(Start + i, i, i))));
            _check(Enumerable.Range(0, 80).Where(i => i % 2 == 0).All(i => lines.Any(l => NewsTexts.Has(l, T(i)))), "lieutenant.news-watched: told in the same way, so all of 40 grave things are shown beside 40 of small matter (" + lines.Count + " lines)");
            // two watches: each line says whose news it is
            lines = OrderNews.Watched(new[] { W("east_guard", Small(Start, 1, 1)), W("river_men", Small(Start + 1, 2, 2)) });
            _check(lines.Any(l => NewsTexts.Has(l, "east_guard") && NewsTexts.Has(l, T(1)) && !NewsTexts.Has(l, T(2))) && lines.Any(l => NewsTexts.Has(l, "river_men") && NewsTexts.Has(l, T(2)) && !NewsTexts.Has(l, T(1))),
                   "contract OrderNews.Watched: the name of the watch stands in the line of its news (" + NewsTexts.Few(lines) + ")");
            lines = OrderNews.Watched(new[] { W("east_guard", Small(Start, 1, 1)), W("river_men", Small(Start + 1, 2, 1)) });
            string all = string.Join(" ", lines);
            _check(NewsTexts.Has(all, "east_guard") && NewsTexts.Has(all, "river_men") && NewsTexts.Has(all, H(1)) && NewsTexts.Has(all, H(2)), "contract OrderNews.Watched: the same news for two watches loses neither watch's name nor lord (" + NewsTexts.Few(lines) + ")");
        }

        // ---------- the two real bundles ----------

        private void RealBundles()
        {
            // as I read them, by the words of lieutenant.news-grave. Spring: the storm of Nanduhirion waits for my decision (10, 12, 16, 18) and is held back (19). Summer: a relief for the place we
            // besiege (7 to 11 and 16 to 45, 35 pieces); lords of ours attacked, by those who ride to them (spring 20; summer 0 to 6, 47 to 53, 55, 57) and those who turn back from one (summer 12 to
            // 15, 46). So the storm leads in spring, and in summer the relief, though the riders are newer
            List<OrderNews.Line> spring = NewsTexts.Real("spring14"), summer = NewsTexts.Real("summer6");
            _check(spring.Count == 22 && summer.Count == 58, "the two real bundles are there, 22 pieces and 58 (" + spring.Count + ", " + summer.Count + ")");
            int[] storm = { 10, 12, 16, 18, 19 }, relief = Enumerable.Range(7, 5).Concat(Enumerable.Range(16, 30)).ToArray(), ride = Enumerable.Range(0, 7).Concat(Enumerable.Range(47, 7)).Concat(new[] { 55, 57 }).ToArray(), back = { 12, 13, 14, 15, 46 };
            string Wrong(List<OrderNews.Line> news, int[] grave)
                => string.Join(", ", Enumerable.Range(0, news.Count).Where(i => OrderNews.Grave(news[i]) != grave.Contains(i)).Select(i => i + (grave.Contains(i) ? " isn't: " : " is: ") + NewsTexts.Short(news[i].Text, 70)));
            string wrong = Wrong(spring, storm.Concat(new[] { 20 }).ToArray());
            _check(wrong == "", "lieutenant.news-grave: of Spring 14 grave are the five pieces about the storm held at Nanduhirion and the rider to Asela, who is attacked, and no lord who waited, stayed inside or has no food (" + (wrong == "" ? "right" : wrong) + ")");
            wrong = Wrong(summer, relief.Concat(ride).Concat(back).ToArray());
            _check(wrong == "", "lieutenant.news-grave: of Summer 6 grave are the 35 warnings of the relief for Nanduhirion, the 16 riders to lords who are attacked and the 5 who turn back, and no lord without food (" + (wrong == "" ? "right" : wrong) + ")");

            // drawn together
            List<OrderNews.Group> groups = OrderNews.Together(spring);
            OrderNews.Group waited = groups.FirstOrDefault(g => g.Count == 12);
            string[] lords = spring.Where(l => l.Text.Contains(" waited 36 hours near Nanduhirion")).Select(l => l.Text.Substring(0, l.Text.IndexOf(" waited ", StringComparison.Ordinal))).ToArray();
            int named = lords.Count(l => waited != null && NewsTexts.Has(waited.Text, l));
            _check(waited != null && !waited.Grave && Math.Abs(waited.Hours - 2199769.23) < 0.01 && named == 6 && NewsTexts.Says(waited.Text, lords.Length - 6),
                   "lieutenant.news-together: the twelve lords who waited near Nanduhirion are one line that names six and counts six, at the newest hour (" + named + " named: " + (waited?.Text ?? Seen(groups)) + ")");
            groups = OrderNews.Together(summer);
            OrderNews.Group warned = groups.FirstOrDefault(g => g.Count == 35);
            _check(warned != null && warned.Grave && NewsTexts.Has(warned.Text, "Nanduhirion") && new[] { "42", "19156", "18225" }.All(NewsTexts.Numbers(warned.Text).Contains), "lieutenant.news-together: the 35 warnings of the relief are one grave line with its 42 lords and both strengths (" + NewsTexts.Short(warned?.Text ?? Seen(groups)) + ")");
            OrderNews.Group riders = groups.FirstOrDefault(g => g.Count == 14);
            string[] ten = { "Elbereth", "Galden", "Farz\u00e1neh", "Tyaska", "Val", "Lasand", "Thalion", "Hauk", "Orvar" };
            _check(riders != null && Math.Abs(riders.Hours - 2200085.254) < 0.01 && new[] { "6259", "4136" }.All(NewsTexts.Numbers(riders.Text).Contains) && !NewsTexts.Numbers(riders.Text).Contains("2376") && NewsTexts.Says(riders.Text, 4),
                   "lieutenant.news-together: the riders to Nali's fight, six in one hour and eight in the next, some an hour off, some nine, are one line of ten lords with the newest numbers, 6,259 against 4,136, that counts the four it doesn't name ("
                   + ten.Count(n => riders != null && NewsTexts.Has(riders.Text, n)) + " of nine named: " + (riders?.Text ?? Seen(groups)) + ")");
            _check(groups.Count == 7 && groups.Sum(g => g.Count) == 58, "lieutenant.news-together: Summer 6 is seven lines for 58 pieces: three fights, one relief, one lot who turned back, two lords without food (" + groups.Count + " lines for " + groups.Sum(g => g.Count) + ")");

            // the message
            foreach ((string name, List<OrderNews.Line> news, string must) in new[] { ("Spring 14", spring, "70447"), ("Summer 6", summer, "19156") })
            {
                List<string> lines = OrderNews.ForLieutenant(news);
                List<OrderNews.Group> shown = NewsTexts.Shown(lines, OrderNews.Together(news));
                string lost = NewsTexts.Lost(lines, news);
                _check(lost == null && shown.All(g => g != null), "lieutenant.news-none-lost: " + name + ", " + news.Count + " pieces of news: all in the message, none only counted (" + (lost ?? lines.Count + " lines") + ")");
                int camp = lines.FindIndex(l => NewsTexts.Has(l, "Nanduhirion") && NewsTexts.Numbers(l).Contains(must)), small = shown.FindIndex(g => g == null || !g.Grave);
                _check(camp == 0, "lieutenant.news-grave: " + name + ": the warning for the camp at Nanduhirion (" + must + ") is the message's first line, before the riders and all small matter (line " + camp + " from 0; the first small one is line " + small + ")");
                _check(shown.Zip(shown.Skip(1), (a, b) => b == null || a != null && (a.Grave || !b.Grave)).All(x => x), "lieutenant.news-none-lost: " + name + ": its grave lines lead (" + string.Concat(shown.Select(g => g == null ? "?" : g.Grave ? "G" : "s")) + ")");
                // what I see, hour by hour as the game goes
                var mine = new List<string>();
                var bad = new List<string>();
                foreach (IGrouping<double, OrderNews.Line> hour in news.GroupBy(l => l.Hours))
                {
                    List<string> i = OrderNews.ForMe(hour);
                    bool grave = hour.Any(OrderNews.Grave);
                    if (i.Count > 3 || grave != i.Count > 0) bad.Add(i.Count + " lines of an hour with " + (grave ? "" : "no ") + "grave news");
                    foreach (string l in i) if (l.Contains(" waited ") || l.Contains("stayed inside") || l.Contains("has food for")) bad.Add(NewsTexts.Short(l, 80));
                    mine.AddRange(i);
                }
                _check(bad.Count == 0, "lieutenant.news-for-me: " + name + ": of each hour at most three lines, of the grave kind only, and none of an hour without (" + (bad.Count == 0 ? mine.Count + " lines in all" : string.Join("; ", bad)) + ")");
                _check(mine.Any(l => NewsTexts.Has(l, "Nanduhirion") && NewsTexts.Numbers(l).Contains(must)), "lieutenant.news-for-me: " + name + ": I see the warning for the camp at Nanduhirion (" + NewsTexts.Few(mine) + ")");
                // as my game had it: all of it at one time
                mine = OrderNews.ForMe(news);
                int left = OrderNews.Together(news).Count(g => g.Grave) - mine.Count;
                _check(mine.Count > 0 && mine.Count <= 3 && NewsTexts.Has(mine[0], "Nanduhirion") && NewsTexts.Numbers(mine[0]).Contains(must), "lieutenant.news-for-me: " + name + ", all at one time: at most three lines, the camp at Nanduhirion the first of them (" + NewsTexts.Few(mine) + ")");
                _check(left <= 0 || NewsTexts.Says(mine.Last(), left) || NewsTexts.Says(mine.Last(), left + 1), "lieutenant.news-for-me: " + name + ", all at one time: the last line says how many more there are (" + left + " or, when it stands for them alone, one more: " + NewsTexts.Short(mine.LastOrDefault(), 1200) + ")");
            }
        }

        // ---------- by chance ----------

        /// <summary>One thing the news of a bundle says, again and again: what the reference knows of it.</summary>
        private sealed class Thing
        {
            public string Token;   // the place or enemy only this thing has
            public bool Grave => Rank < 9;
            public Func<string, string, string> Say;   // a lord and a number: the text
            public bool Lords, Ended;
            public int Rank;       // how grave, 1 the gravest; 9 small matter
            public int Count;
            public double Newest = double.MinValue;
            public readonly HashSet<string> Of = new HashSet<string>(), Last = new HashSet<string>();   // its lords; the numbers of its newest hour
        }

        private static Thing MadeThing(Random r, int i)
        {
            string at = T(i), foe = Z(i);
            switch (r.Next(13))
            {
                case 0: return new Thing { Token = at, Rank = 9, Lords = true, Say = (h, n) => NewsTexts.Waited(h, at, n + " of 950") };
                case 1: return new Thing { Token = at, Rank = 9, Lords = true, Say = (h, n) => NewsTexts.Stayed(h, at, n) };
                case 2: return new Thing { Token = at, Rank = 9, Lords = true, Say = (h, n) => NewsTexts.Rested(h, at, n) };
                case 3: return new Thing { Token = at, Rank = 1, Say = (h, n) => NewsTexts.Relief(at, n) };
                case 4: return new Thing { Token = at, Rank = 2, Say = (h, n) => NewsTexts.Decide(at, n) };
                case 5: return new Thing { Token = at, Rank = 2, Lords = true, Say = (h, n) => NewsTexts.Holds(h, at, n) };
                case 6: return new Thing { Token = at, Rank = 3, Lords = true, Say = (h, n) => NewsTexts.Besieged(at, h, n) };
                case 7: return new Thing { Token = foe, Rank = 4, Lords = true, Say = (h, n) => NewsTexts.Rides(h, foe, there: h[1] == 'a' ? "an hour" : "7 hours", ours: n) };
                case 8: return new Thing { Token = at, Rank = 3, Lords = true, Say = (h, n) => NewsTexts.Fallen(at, h) };
                case 9: return new Thing { Token = at, Rank = 4, Lords = true, Ended = true, Say = (h, n) => NewsTexts.Taken(h, at) };
                case 10: return new Thing { Token = at, Rank = 5, Lords = true, Ended = true, Say = (h, n) => NewsTexts.NextRefused(h, at) };
                case 11: return new Thing { Token = at, Rank = 9, Lords = true, Say = (h, n) => NewsTexts.Arrived(h, at) };
                default: return new Thing { Token = at, Rank = 9, Lords = true, Ended = true, Say = (h, n) => NewsTexts.Supplied(h, at, n) };
            }
        }

        private void ByChance()
        {
            var r = new Random(1091);
            var wrong = new Dictionary<string, string>();   // what, and the first bundle it went wrong in
            var bad = new Dictionary<string, int>();
            void Bad(string what, string how) { bad[what] = bad.TryGetValue(what, out int n) ? n + 1 : 1; if (!wrong.ContainsKey(what)) wrong[what] = how; }
            const int bundles = 220;
            long pieces = 0;
            for (int b = 0; b < bundles; b++)
            {
                int size = b % 22 == 0 ? r.Next(1000, 3001) : b % 5 == 0 ? r.Next(100, 600) : r.Next(0, 90), things = Math.Min(400, r.Next(1, 1 + Math.Max(1, size / r.Next(1, 9))));
                bool sameHour = b % 7 == 3;
                List<Thing> of = Enumerable.Range(0, things).Select(i => MadeThing(r, b * 400 % 60000 + i)).ToList();
                var news = new List<OrderNews.Line>();
                for (int i = 0; i < size; i++)
                {
                    Thing t = of[r.Next(things)];
                    string lord = H(r.Next(b % 3 == 0 ? 8 : 400)), n = r.Next(200, 900).ToString(CultureInfo.InvariantCulture);
                    string text = t.Say(lord, n);
                    double hours = sameHour ? Start : Start + r.Next(0, 24 * 20 * 4) / 4.0;   // up to twenty days, in no order
                    news.Add(new OrderNews.Line { Hours = hours, Kind = t.Ended ? "order_ended" : text.EndsWith("as ordered.", StringComparison.Ordinal) ? "order_arrived" : "tool", Text = text, Party = r.Next(12) == 0 ? null : NewsTexts.Party(lord), Place = t.Ended || t.Token[0] == 'Z' ? null : NewsTexts.Id(t.Token) });
                    t.Count++;
                    t.Of.Add(lord);
                    if (hours > t.Newest) { t.Newest = hours; t.Last.Clear(); }
                    if (hours == t.Newest && NewsTexts.Numbers(text).Contains(n)) t.Last.Add(n);
                }
                pieces += size;
                of.RemoveAll(t => t.Count == 0);
                string which = "bundle " + b + " of " + size + " pieces: ";
                List<OrderNews.Group> groups;
                List<string> lines, mine;
                try { groups = OrderNews.Together(news); lines = OrderNews.ForLieutenant(news) ?? new List<string>(); mine = OrderNews.ForMe(news) ?? new List<string>(); }
                catch (Exception e) { Bad("ended", which + e.GetType().Name + ": " + e.Message); continue; }
                if (groups.Sum(g => g.Count) != size) Bad("sum", which + "the lines stand for " + groups.Sum(g => g.Count));
                if (groups.Count != of.Count) Bad("one line each", which + groups.Count + " lines for " + of.Count + " things");
                ILookup<string, OrderNews.Group> by = groups.SelectMany(g => Regex.Matches(g.Text ?? "", @"\b[TZ][a-z]{6}\b").Cast<Match>().Select(m => m.Value).Distinct().Select(n => (n, g))).ToLookup(x => x.n, x => x.g);
                foreach (Thing t in of)
                {
                    List<OrderNews.Group> its = by[t.Token].ToList();
                    if (its.Count == 0) { Bad("facts", which + t.Token + " stands in no line"); continue; }
                    OrderNews.Group g0 = its[0];
                    if (its.Count == 1 && g0.Count != t.Count) Bad("counts", which + t.Token + " has " + t.Count + ", its line stands for " + g0.Count);
                    if (Math.Abs(its.Max(g => g.Hours) - t.Newest) > 1e-6) Bad("hour", which + t.Token + ": " + (its.Max(g => g.Hours) - Start) + ", the newest is " + (t.Newest - Start));
                    if (t.Last.Count > 0 && !its.Any(g => NewsTexts.Numbers(g.Text).Any(t.Last.Contains))) Bad("numbers", which + t.Token + " has none of the newest hour's numbers (" + string.Join(", ", t.Last.Take(5)) + "): " + NewsTexts.Short(g0.Text, 160));
                    if (its.Any(g => g.Grave != t.Grave)) Bad("grave", which + NewsTexts.Short(g0.Text, 100) + (g0.Grave ? " is grave" : " isn't grave"));
                    if (!t.Lords || its.Count != 1) continue;
                    int named = t.Of.Count(h => NewsTexts.Has(g0.Text, h)), left = t.Of.Count - Math.Min(6, t.Of.Count);
                    if (named != Math.Min(6, t.Of.Count) || left > 0 && !NewsTexts.Says(g0.Text, left)) Bad("names", which + t.Of.Count + " lords, " + named + " named, the other " + left + " to be counted: " + NewsTexts.Short(g0.Text, 200));
                }
                Dictionary<string, int> kinds = of.ToDictionary(t => t.Token, t => t.Rank);
                int RankOf(string text) => Regex.Matches(text ?? "", @"\b[TZ][a-z]{6}\b").Cast<Match>().Where(m => kinds.ContainsKey(m.Value)).Select(m => kinds[m.Value]).DefaultIfEmpty(0).First();
                List<(int rank, double hours)> order = groups.Select(g => (RankOf(g.Text), g.Hours)).ToList();
                if (order.Zip(order.Skip(1), (x, y) => x.rank < y.rank || x.rank == y.rank && x.hours >= y.hours).Any(ok => !ok)) Bad("order", which + string.Join(" ", order.Take(12).Select(x => x.rank + "@" + (x.hours - Start))));
                // the message
                string lost = NewsTexts.Lost(lines, news);
                if (lost != null) Bad("lost", which + lost);
                List<OrderNews.Group> shown = NewsTexts.Shown(lines, groups).Where(g => g != null).ToList();
                int grave = groups.Count(g => g.Grave), rest = groups.Count - grave;
                if (shown.Count(g => g.Grave) != grave) Bad("grave cut", which + shown.Count(g => g.Grave) + " of " + grave + " grave lines");
                if (shown.Count(g => !g.Grave) != Math.Min(30, rest) || lines.Count != grave + Math.Min(30, rest) + (rest > 30 ? 1 : 0)) Bad("lines", which + lines.Count + " lines for " + grave + " grave things and " + rest + " others");
                if (shown.Zip(shown.Skip(1), (x, y) => x.Grave || !y.Grave).Any(ok => !ok)) Bad("leads", which + string.Concat(shown.Select(g => g.Grave ? "G" : "s")));
                double oldest = shown.Where(g => !g.Grave).Select(g => g.Hours).DefaultIfEmpty(double.MaxValue).Min();
                if (groups.Except(shown).Any(g => g.Hours > oldest + 1e-6)) Bad("newest shown", which + "one left out is newer than one shown");
                // what I see
                if (mine.Count > 3 || mine.Count > 0 != grave > 0 || of.Any(t => !t.Grave && mine.Any(l => NewsTexts.Has(l, t.Token)))) Bad("mine", which + grave + " grave things: " + NewsTexts.Few(mine));
                List<int> seen = mine.Select(RankOf).Where(x => x > 0).ToList(), gravest = order.Take(seen.Count).Select(x => x.rank).ToList();
                if (!seen.SequenceEqual(gravest)) Bad("mine gravest", which + "I see kinds " + string.Join(" ", seen) + ", the gravest are " + string.Join(" ", gravest));
            }
            string on = " (" + bundles + " bundles by chance, " + pieces.ToString("N0", CultureInfo.InvariantCulture) + " pieces, at one hour or in the wrong order";
            void All(string what, string label) => _check(!wrong.ContainsKey(what), label + on + (wrong.TryGetValue(what, out string how) ? "; wrong in " + bad[what] + ", first in " + how : "") + ")");
            All("ended", "contract OrderNews: no bundle ends it with an error");
            All("sum", "contract OrderNews.Group: the counts of the lines make up all that came");
            All("one line each", "lieutenant.news-together: as many lines as different things were said");
            All("facts", "lieutenant.news-together: each names its place or enemy");
            All("counts", "contract OrderNews.Group: Count is how many pieces said so");
            All("hour", "lieutenant.news-together: the newest hour");
            All("numbers", "lieutenant.news-together: the newest numbers");
            All("grave", "lieutenant.news-grave: grave or not as the entry has it, for all of a line");
            All("names", "lieutenant.news-names: six lords named, the others a count");
            All("order", "contract OrderNews.Together: the grave ones first, in the entry's order, and of the same kind the newest first");
            All("mine gravest", "lieutenant.news-for-me: what I see is the gravest of it, the newest of the same kind");
            All("lost", "lieutenant.news-none-lost: a message's lines and the count in its last one make up all that came");
            All("grave cut", "lieutenant.news-beyond: grave news is always shown");
            All("lines", "lieutenant.news-lines: of the rest at most thirty lines, and a count only when there are more");
            All("leads", "lieutenant.news-none-lost: the gravest first");
            All("newest shown", "lieutenant.news-beyond: of the rest the newest");
            All("mine", "lieutenant.news-for-me: at most three lines, only of the grave kind, and none without grave news");
        }

        private void OddByChance()
        {
            var r = new Random(14);
            string[] bits = { "besieged", "is", "of", "Dale", "Val", "Valdis", "the storm", "lord", "\"", "(", ")", ":", ".", "%", "nobody", "a", "relief", "\u00c6lfwynn", "\u6f22\u5b57", "[town_1]", "{0}", "\\", "conversation.txt", "more", "and", "|", "\t" };
            string Odd()
            {
                if (r.Next(150) == 0) return string.Join(r.Next(2) == 0 ? " " : "", Enumerable.Repeat("besieged", r.Next(1, 700)));   // very long
                switch (r.Next(12))
                {
                    case 0: return "";
                    case 1: return "   ";
                    case 2: return new string('x', r.Next(1, 90));
                    case 3: return "The same words with " + r.Next(100000) + " in them";
                    case 4: return r.Next(100000).ToString(CultureInfo.InvariantCulture);
                    case 5: return "line one\nline " + r.Next(5) + "\r\nline three";
                    case 6: return NewsTexts.Waited(new[] { "Val", "Valdis", "Valdis Val", "" }[r.Next(4)], new[] { "Moria", "Eastern Moria", "" }[r.Next(3)]);
                    case 7: return NewsTexts.Taken(H(r.Next(4)), "").Substring(0, r.Next(1, 40));
                    default: return string.Join(" ", Enumerable.Range(0, r.Next(1, 14)).Select(_ => bits[r.Next(bits.Length)]));
                }
            }
            var wrong = new List<string>();
            const int bundles = 140;
            for (int b = 0; b < bundles; b++)
            {
                int size = b % 70 == 0 ? 3000 : r.Next(0, 160);
                bool sameHour = b % 4 == 1;
                List<OrderNews.Line> news = Enumerable.Range(0, size).Select(_ => new OrderNews.Line
                {
                    Hours = sameHour ? 5 : r.Next(12) == 0 ? -r.Next(100) : r.NextDouble() * 1e6, Kind = new[] { "tool", "tool", "order_ended", "order_arrived" }[r.Next(4)], Text = Odd(), Party = r.Next(3) == 0 ? null : "p" + r.Next(30), Place = r.Next(3) == 0 ? null : "t" + r.Next(9)
                }).ToList();
                string which = "bundle " + b + " of " + size + ": ";
                try
                {
                    int all = OrderNews.Together(news).Sum(g => g.Count), empty = news.Count(l => string.IsNullOrWhiteSpace(l.Text));
                    if (all > size || all < size - empty) { wrong.Add(which + "the lines stand for " + all + ", " + empty + " have no words"); continue; }
                    string lost = NewsTexts.Lost(OrderNews.ForLieutenant(news), news);
                    if (lost != null) wrong.Add(which + lost);
                    int mine = (OrderNews.ForMe(news) ?? new List<string>()).Count;
                    if (mine > 3) wrong.Add(which + mine + " lines for me");
                    OrderNews.Watched(news.Select((l, i) => W("w" + i % 3, l)));
                }
                catch (Exception e) { wrong.Add(which + e.GetType().Name + ": " + e.Message); }
            }
            _check(wrong.Count == 0, "lieutenant.news-none-lost: news with odd words, none, very many, no lord and no place, at any hour: nothing lost and no error (" + bundles + " bundles by chance"
                   + (wrong.Count == 0 ? "" : "; wrong in " + wrong.Count + ", first " + NewsTexts.Short(wrong[0], 400)) + ")");
        }
    }

    /// <summary>The way of order news through the game's side, in a domain that has the game's DLLs. Each line it returns is a check: "+" or "-", then its words; "(...)" is a part's time.</summary>
    internal sealed class OrderNewsBox : MarshalByRefObject
    {
        private readonly List<string> _lines = new List<string>();

        public string[] Run(string dir, string[] only)
        {
            InstalledGame.Find();
            return Checks(dir, only);
        }

        private string[] Checks(string dir, string[] only)
        {
            try { new OrderNewsWay(dir, (ok, what) => _lines.Add((ok ? "+" : "-") + what), t => _lines.Add(t)) { Only = only }.Run(); }
            catch (Exception e) { _lines.Add("-contract On the way: the way of order news could not be walked on the game's own types: " + e.ToString().Replace("\r\n", " | ")); }
            return _lines.ToArray();
        }
    }

    /// <summary>From an hour of the game (Lieutenant.Heard) to the message's file, the conversation's files, my window and the game's message log, through answers and loads.</summary>
    internal sealed class OrderNewsWay : LieutenantWorld
    {
        public string[] Only = new string[0];
        private readonly Action<string> _time;
        private double _now;
        private int _campaign, _session;

        public OrderNewsWay(string dir, Action<bool, string> check, Action<string> time) : base(dir, check) { _time = time; }

        public void Run()
        {
            // nothing of mine has set them in this domain
            _check(OrderNews.MostLines == 30, "lieutenant.news-lines: 30 lines when nobody has set it (" + OrderNews.MostLines + ")");
            _check(OrderNews.MyLines == 3, "lieutenant.news-my-lines: 3 lines when nobody has set it (" + OrderNews.MyLines + ")");
            _check(OrderNews.MostNames == 6, "lieutenant.news-names: 6 lords when nobody has set it (" + OrderNews.MostNames + ")");
            Bridge.CampaignId = "order-news-0";
            World();
            // one lord and my castle have names, for the news the module words itself
            void Call(object of, string name) { FieldInfo f = Field(of.GetType(), "_name"); f.SetValue(of, Activator.CreateInstance(f.FieldType, name, null)); }
            Call(Of("lord_girion"), "Girion");
            TaleWorlds.CampaignSystem.Settlements.Settlement castle = TaleWorlds.CampaignSystem.Settlements.Settlement.Find("castle_mine");
            Put(castle, "Party", Bare<TaleWorlds.CampaignSystem.Party.PartyBase>());   // the game looks for a name there first
            Call(castle, "Dale Keep");
            Named("on the way, an hour's news", AnHour);
            Named("on the way, the real bundles", RealOnes);
            Named("on the way, very many and no answer", VeryMany);
            Named("on the way, answered or not", AnsweredOrNot);
            Named("on the way, answers that tell nothing", NoAnswer);
            Named("on the way, wakes nobody", WakesNobody);
            Named("on the way, a wake's message", AWake);
            Named("on the way, my words", MyWords);
            Named("on the way, my window", MyWindow);
            Named("on the way, a watch follows", AWatch);
            Named("on the way, a load", ALoad);
            Named("on the way, a load of an older save", AnOlderSave);
            Named("on the way, a load after a wake", LoadAfterWake);
            Named("on the way, another game", AnotherGame);
            Named("on the way, what a load leaves alone", LoadLeavesAlone);
            Named("on the way, a camp of ours attacked", CampAttacked);
            Named("on the way, news the game's side marks", MarkedKinds);
            Named("on the way, a watch's news over a load", WatchAndLoad);
            Named("on the way, a next order refused later", RefusedLater);
            Named("on the way, by chance", ByChance);
        }

        // ---------- the game, its clock and its saves ----------

        private void Named(string name, Action part)
        {
            if (Only.Length > 0 && !Only.Any(name.Contains)) return;
            var clock = Stopwatch.StartNew();
            try
            {
                NewGame();
                part();
            }
            catch (Exception e) { _check(false, "contract " + name + ": could be walked to its end: " + e.ToString().Replace("\r\n", " | ")); }
            _time("(" + name + ": " + clock.ElapsedMilliseconds + " ms)");
        }

        private void At(double hours)
        {
            _now = hours;
            Put(Field(typeof(Campaign), "MapTimeTracker").GetValue(Campaign.Current), "_numTicks", Field(typeof(CampaignTime), "_numTicks").GetValue(CampaignTime.Hours((float)hours)));
        }

        /// <summary>A new campaign with nothing said in it, its hour 112,000.</summary>
        private void NewGame()
        {
            Bridge.CampaignId = "order-news-" + ++_campaign;
            At(112000);
            LoadGame(new History { Found = "new" });
            Fresh();
            Mod(true);
        }

        /// <summary>The game is saved: what a load of this save finds, from the note the module itself writes at a save.</summary>
        private JObject Save(string name = "TEST")
        {
            Quiet();
            Flush();
            At(_now + 1);
            JObject note = Json.Raw(Json.Line(Bridge.History.NoteFor(name, _now)));
            At(_now + 1);
            return note;
        }

        /// <summary>That save is loaded: its hour, the sessions it came through, and a session of its own from here on.</summary>
        private void Load(JObject note, bool atOnce = false, Action meanwhile = null) { double hours = (double)note["hours"]; LoadGame(History.FromNote(note), atOnce, hours, meanwhile); }

        /// <summary>
        /// A load as the bridge makes it (LieutenantWorld.Load, with the save's history). atOnce: what the helper is at, and what it has just handed to the frames, hasn't had its turn yet.
        /// meanwhile: happens once the lieutenant has been set up anew, before the helper has.
        /// </summary>
        private void LoadGame(History h, bool atOnce = false, double hours = double.NaN, Action meanwhile = null)
        {
            if (!atOnce) { Quiet(); Flush(); }
            h.Load = Bridge.CampaignId + "-session-" + ++_session;
            Bridge.LoadId = h.Load;
            Bridge.LoadedAt = hours;
            Bridge.History = h;
            if (!double.IsNaN(hours)) At(hours);
            _agent = AgentOf("player_k", "lieutenant", "lieutenant");
            _enemys = AgentOf("mordor", "realm", "mordor");
            _sameRealm = AgentOf("player_k", "realm", "steward");
            Bridge.Configs = new List<AgentConfig> { _agent.Config, _enemys.Config, _sameRealm.Config };
            int next = Background.NewGame();
            Lieutenant.Reset();
            Lieutenant.Restore(h);
            meanwhile?.Invoke();
            var all = new List<RealmAgent> { _agent, _enemys, _sameRealm };
            Background.PostNewGame(next, () => Put(null, "_all", all, typeof(Agents)));
            Background.Ask(() => true, 20000, out bool _);
            Quiet();
            Letter();
        }

        private static void Flush() => Background.Ask(() => { Files.FlushAll(); return true; }, 20000, out bool _);

        // ---------- news, my words, answers ----------

        private static Trigger Told(OrderNews.Line l) => new Trigger { Hours = l.Hours, Kind = l.Kind, Text = l.Text, Party = l.Party, Place = l.Place };

        /// <summary>An hour of the game brings this news, on the helper's thread as in the game.</summary>
        private void Hear(IEnumerable<OrderNews.Line> news)
        {
            List<Trigger> hour = news.Select(Told).ToList();
            Background.Ask(() => { Lieutenant.Heard(hour); return true; }, 60000, out bool _);
            Quiet();
        }

        /// <summary>So many pieces of news of this hour, each of a lord and a place of its own from this number on; every fifth is grave.</summary>
        private List<OrderNews.Line> Make(int from, int count, bool grave = true)
            => Enumerable.Range(from, count).Select(i => grave && i % 5 == 0 ? NewsTexts.Line(_now, NewsTexts.Besieged(NewsTexts.Place(i), NewsTexts.Lord(i)), NewsTexts.Lord(i), NewsTexts.Place(i))
                                                       : NewsTexts.Line(_now, NewsTexts.Stayed(NewsTexts.Lord(i), NewsTexts.Place(i)), NewsTexts.Lord(i), NewsTexts.Place(i))).ToList();

        /// <summary>The game goes on an hour, which brings this news.</summary>
        private List<OrderNews.Line> HearNew(int from, int count, bool grave = true)
        {
            At(_now + 1);
            List<OrderNews.Line> news = Make(from, count, grave);
            Hear(news);
            return news;
        }

        /// <summary>I write to my lieutenant; the message as it is sent.</summary>
        private JObject Write(string words)
        {
            Lieutenant.OnPlayerSays(words);
            JObject chat = Letter();
            if (chat == null || (string)chat["said"] != words) _check(false, "contract On the way: my words reach the lieutenant as chat.json (" + Seen(chat) + ")");
            return chat;
        }

        private static List<string> News(JObject chat) => (chat?["order_news"] as JArray ?? new JArray()).Select(x => (string)x).ToList();
        private static List<string> Past(JObject chat) => (chat?["history"] as JArray ?? new JArray()).Select(x => (string)x).ToList();
        private static bool Woken(JObject chat) => (string)chat?["kind"] == "watch" && string.IsNullOrEmpty((string)chat["said"]);

        /// <summary>The message's order news stands for just this news: its lines and the count in the last one make it up, and nothing else is in it (null: so it does).</summary>
        private static string Wrong(JObject chat, params List<OrderNews.Line>[] news)
        {
            List<OrderNews.Line> all = news.SelectMany(n => n).ToList();
            List<string> lines = News(chat);
            if (chat == null) return "no message";
            if (all.Count == 0) return lines.Count == 0 ? null : "order news where there is none: " + NewsTexts.Few(lines, 2);
            if (lines.Count == 0) return "no order news, " + all.Count + " pieces waited";
            string lost = NewsTexts.Lost(lines, all);
            if (lost != null) return lost;
            // each piece is of a place of its own, so whose it is can be seen
            var places = new HashSet<string>(all.SelectMany(l => PlacesIn(l.Text)));
            string other = lines.SelectMany(PlacesIn).FirstOrDefault(p => !places.Contains(p));
            return other == null ? null : "it tells of " + other + ", which isn't among it";
        }
        private static IEnumerable<string> PlacesIn(string text) => Regex.Matches(text ?? "", @"\bT[a-z]{6}\b").Cast<Match>().Select(m => m.Value).Distinct().Where(n => Regex.IsMatch(n, "^T[aeiou][bdglmnrst][aeiou][bdglmnrst][aeiou][bdglmnrst]$"));

        /// <summary>What NewsSince holds against what it should, by their texts, kinds, parties and places (null: just that).</summary>
        private static string Since(params List<OrderNews.Line>[] news)
        {
            List<OrderNews.Line> want = news.SelectMany(n => n).ToList(), has = Lieutenant.NewsSince() ?? new List<OrderNews.Line>();
            string Key(OrderNews.Line l) => l.Kind + "|" + l.Party + "|" + l.Place + "|" + l.Text;
            List<string> missing = want.Select(Key).ToList(), over = new List<string>();
            foreach (OrderNews.Line l in has) if (!missing.Remove(Key(l))) over.Add(Key(l));
            if (missing.Count == 0 && over.Count == 0) return null;
            return has.Count + " pieces, not " + want.Count + (missing.Count > 0 ? "; missing " + NewsTexts.Short(missing[0], 120) : "") + (over.Count > 0 ? "; not among it " + NewsTexts.Short(over[0], 120) : "");
        }

        /// <summary>My window's lines, as they are kept while it is shut.</summary>
        private static List<string> Window() => ((List<KeyValuePair<string, uint>>)typeof(LieutenantWindow).GetField("Lines", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null)).Select(l => l.Key).ToList();

        private static string ReadShared(string file)
        {
            Flush();
            if (!File.Exists(file)) return "";
            using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var sr = new StreamReader(fs, Encoding.UTF8)) return sr.ReadToEnd();
        }
        /// <summary>The save's conversation as it is kept (chat.jsonl), and as my lieutenant can read it whole (conversation.txt).</summary>
        private static List<JObject> Kept() => ReadShared(Path.Combine(Paths.Data(Bridge.CampaignId), "lieutenant", "chat.jsonl")).Split('\n').Where(l => l.Trim().Length > 0).Select(Json.Raw).ToList();
        private string Whole() => ReadShared(Path.Combine(_dir, "lieutenant", "conversation.txt"));

        // ---------- the parts ----------

        private void AnHour()
        {
            JObject before = Write("How do we stand?");
            _check(before["order_news"] == null || before["order_news"].Type == JTokenType.Null, "contract On the way: order_news is null when there is none (" + before["order_news"] + ")");
            Answer(Number(before));
            List<OrderNews.Line> news = HearNew(0, 9);
            _check(Since(news) == null, "contract Lieutenant.NewsSince: the nine pieces of an hour, each with its kind, its party and its place (" + (Since(news) ?? "just those") + ")");
            _check(Lieutenant.NewsSince().All(l => Math.Abs(l.Hours - _now) < 1), "contract Lieutenant.NewsSince: and their hour (" + string.Join(", ", Lieutenant.NewsSince().Select(l => l.Hours).Distinct()) + ", it is " + _now + ")");
            JObject chat = Write("And now?");
            _check(Wrong(chat, news) == null, "lieutenant.news-none-lost: the next message brings all nine, not the first six (" + (Wrong(chat, news) ?? News(chat).Count + " lines") + ")");
            _check(News(chat).SequenceEqual(OrderNews.ForLieutenant(news)), "contract On the way: order_news are the lines of ForLieutenant (" + NewsTexts.Few(News(chat), 2) + ")");
            string whole = Whole();
            List<string> kept = Kept().Where(l => (string)l["k"] == "heard").Select(l => (string)l["t"] ?? "").ToList();
            _check(news.All(l => kept.Any(t => NewsTexts.Has(t, l.Text))), "contract On the way: all nine stand in the save's conversation (chat.jsonl, k = heard), word for word (" + news.Count(l => kept.Any(t => NewsTexts.Has(t, l.Text))) + ")");
            _check(news.All(l => NewsTexts.Has(whole, l.Text)), "contract On the way: and in conversation.txt, word for word (" + news.Count(l => NewsTexts.Has(whole, l.Text)) + " of 9)");
            Answer(Number(chat));
            // one text from many lords is as many pieces
            At(_now + 1);
            news = Enumerable.Range(0, 35).Select(i => NewsTexts.Line(_now, NewsTexts.Relief("Tabadab"), NewsTexts.Lord(i), "Tabadab")).ToList();
            Hear(news);
            _check(Since(news) == null, "lieutenant.news-none-lost: the same warning from 35 lords is 35 pieces of news (" + (Since(news) ?? "just those") + ")");
            // the long ones too, word for word
            var longOnes = new[] { NewsTexts.Relief("Tabadab"), NewsTexts.Decide("Tabadab"), NewsTexts.DecideOthers("Tabadab") };
            Hear(longOnes.Skip(1).Select(t => NewsTexts.Line(_now, t, NewsTexts.Lord(1), "Tabadab")));
            chat = Write("What of the relief?");
            whole = Whole();
            kept = Kept().Where(l => (string)l["k"] == "heard").Select(l => (string)l["t"] ?? "").ToList();
            int inWhole = longOnes.Count(t => NewsTexts.Has(whole, t)), inSave = longOnes.Count(t => kept.Any(k => NewsTexts.Has(k, t)));
            _check(inWhole == 3 && inSave == 3, "contract On the way: news of 700 letters and more stands whole in conversation.txt and in the save's conversation (" + inWhole + " and " + inSave + " of 3)");
            Answer(Number(chat));
            Hear(news);
            // what is no order news; news with no words, no lord, no place
            At(_now + 1);
            Background.Ask(() =>
            {
                Lieutenant.Heard(new List<Trigger>
                {
                    new Trigger { Hours = _now, Kind = "enemy_in_view", Text = "Enemy lord Vrakthar, 263 men, near Tababab.", Party = "lord_v_party_1" }, new Trigger { Hours = _now, Kind = "raided", Text = "Orc Village is being raided." },
                    new Trigger { Hours = _now, Kind = "order_arrived", Text = NewsTexts.Arrived("Stein", "Togogog"), Party = "lord_stein_party_1" }, new Trigger { Hours = _now, Kind = "tool", Text = null }, new Trigger { Hours = _now, Kind = "order_ended", Text = "  " }, new Trigger { Hours = _now, Kind = "tool", Text = NewsTexts.Stayed("Lek", "Tagagag") }
                });
                return true;
            }, 20000, out bool ran);
            Quiet();
            List<OrderNews.Line> has = Lieutenant.NewsSince();
            _check(ran && has.Count(l => !string.IsNullOrWhiteSpace(l.Text)) == 37 && has.Any(l => l.Kind == "order_arrived" && NewsTexts.Has(l.Text, "Togogog")) && has.Any(l => NewsTexts.Has(l.Text, "Tagagag") && l.Party == null && l.Place == null) && !has.Any(l => l.Text != null && (l.Text.Contains("Vrakthar, 263") || l.Text.Contains("raided"))),
                   "lieutenant.news: only what is said of an order is order news, also that a lord arrived as ordered, and also without a lord and a place; an hour with news that has no words in it is taken as well (" + has.Count + " pieces" + (ran ? "" : ", and Heard ended early") + ")");
            Background.Ask(() => { Lieutenant.Heard(new List<Trigger>()); return true; }, 20000, out ran);
            _check(ran, "contract Lieutenant.Heard: an hour without news");
        }

        private void RealOnes()
        {
            foreach (string name in new[] { "spring14", "summer6" })
            {
                NewGame();
                var shown = new List<string>();
                Action<InformationMessage> hears = m => shown.Add(m.Information ?? "");
                List<OrderNews.Line> news = NewsTexts.Real(name);
                InformationManager.DisplayMessageInternal += hears;
                try { foreach (IGrouping<double, OrderNews.Line> hour in news.GroupBy(l => l.Hours)) { At(_now + 1); Hear(hour); } }
                finally { InformationManager.DisplayMessageInternal -= hears; }
                JObject chat = Write("What happened?");
                string wrong = Wrong(chat, news), number = name == "summer6" ? "19156" : "70447";
                _check(wrong == null && News(chat).Any(l => NewsTexts.Has(l, "Nanduhirion") && NewsTexts.Numbers(l).Contains(number)), "lieutenant.news-none-lost: the " + news.Count + " pieces of " + name + ", hour by hour, are all in the message, the warning for the camp at Nanduhirion among them (" + (wrong ?? NewsTexts.Few(News(chat), 2)) + ")");
                _check(shown.Any(l => NewsTexts.Has(l, "Nanduhirion") && NewsTexts.Numbers(l).Contains(number)) && Window().Any(l => NewsTexts.Has(l, "Nanduhirion") && NewsTexts.Numbers(l).Contains(number)), "lieutenant.news-for-me: and I saw it as it came, in the message log and in my window (" + shown.Count + " lines: " + NewsTexts.Few(shown, 2) + ")");
                // all of it at one time, as on fast-forward
                NewGame();
                shown.Clear();
                InformationManager.DisplayMessageInternal += hears;
                int had = Window().Count;
                try { Hear(news); }
                finally { InformationManager.DisplayMessageInternal -= hears; }
                List<string> window = Window().Skip(had).ToList();
                _check(window.Count > 0 && window.Count <= 3 && shown.Count == window.Count && NewsTexts.Has(window[0], "Nanduhirion") && NewsTexts.Numbers(window[0]).Contains(number), "lieutenant.news-my-lines: " + name + ", its " + news.Select(l => l.Hours).Distinct().Count()
                       + " hours at one time: at most three lines in window and log, the camp at Nanduhirion the first (" + window.Count + " and " + shown.Count + ": " + NewsTexts.Few(window, 3) + ")");
                string small = shown.Concat(Window()).FirstOrDefault(l => l.Contains(" waited 36 hours") || l.Contains("stayed inside") || l.Contains("has food for"));
                _check(small == null, "lieutenant.news-for-me: and nothing of the small matter around it (" + NewsTexts.Short(small) + ")");
            }
        }

        private void VeryMany()
        {
            At(_now + 1);
            List<OrderNews.Line> all = Make(0, 2700, false).Concat(Make(2700, 300)).ToList();
            Hear(all);
            JObject chat = Write("One.");
            string wrong = Wrong(chat, all);
            _check(wrong == null, "lieutenant.news-none-lost: 3,000 pieces of one hour: the message stands for them all (" + (wrong ?? News(chat).Count + " lines") + ")");
            string whole = Whole();
            HashSet<string> kept = new HashSet<string>(Kept().Where(l => (string)l["k"] == "heard").SelectMany(l => PlacesIn((string)l["t"])));
            int inFile = all.Count(l => NewsTexts.Has(whole, l.Text)), inSave = all.Count(l => PlacesIn(l.Text).All(kept.Contains));
            _check(inFile == 3000 && inSave == 3000, "lieutenant.news-beyond: all of them stand word for word in the conversation's file, and in the save's (" + inFile + ", " + inSave + ")");
            // no answer comes, and I go on writing
            for (int i = 1; i <= 7; i++)
            {
                all.AddRange(HearNew(3000 + i * 10, 7));
                chat = Write("Are you there? (" + i + ")");
                wrong = wrong ?? (Wrong(chat, all) is string w ? "message " + i + ": " + w : null);
            }
            _check(wrong == null, "lieutenant.news-answered: seven messages without an answer, news before each: every one of them brings all of it again (" + (wrong ?? "all " + all.Count + " pieces in the last") + ")");
            _check(Since(all) == null, "contract Lieutenant.NewsSince: and all of it still waits (" + (Since(all) ?? all.Count + " pieces") + ")");
            Answer(Number(chat));
            _check(Since() == null, "lieutenant.news-answered: once the last of them is answered, none waits any more (" + (Since() ?? "none") + ")");
            chat = Write("Good.");
            _check(Wrong(chat) == null, "lieutenant.news-answered: and the next message brings none of it (" + (Wrong(chat) ?? "none") + ")");
        }

        private void AnsweredOrNot()
        {
            List<OrderNews.Line> a = HearNew(100, 6);
            JObject one = Write("One.");
            _check(Wrong(one, a) == null && Since(a) == null, "lieutenant.news-answered: sent isn't told: while the message waits for its answer, its news waits too (" + (Wrong(one, a) ?? Since(a) ?? "so it does") + ")");
            List<OrderNews.Line> b = HearNew(200, 6);
            Answer(Number(one));
            _check(Since(b) == null, "lieutenant.news-answered: news that came after the message and before its answer isn't told by that answer (" + (Since(b) ?? "it still waits") + ")");
            JObject two = Write("Two.");
            _check(Wrong(two, b) == null, "lieutenant.news-answered: the next message brings it, and nothing told before (" + (Wrong(two, b) ?? "so it does") + ")");
            // a second message before the first has its answer
            List<OrderNews.Line> c = HearNew(300, 6);
            JObject three = Write("Three.");
            _check(Wrong(three, b, c) == null, "lieutenant.news-answered: an unanswered message's news goes with the next one, beside the new (" + (Wrong(three, b, c) ?? "so it does") + ")");
            Answer(Number(two));
            _check(Since(c) == null, "lieutenant.news-answered: an answer to the older of two messages tells what that one held, no more (" + (Since(c) ?? "the newer one's own news still waits") + ")");
            List<OrderNews.Line> d = HearNew(400, 6);
            JObject four = Write("Four.");
            _check(Wrong(four, c, d) == null, "lieutenant.news-answered: and what only the newer one held comes again until that is answered (" + (Wrong(four, c, d) ?? "so it does") + ")");
            Answer(Number(three));
            Answer(Number(four));
            _check(Since() == null, "lieutenant.news-answered: both answered, none waits (" + (Since() ?? "none") + ")");
            // the answers come the other way round: the later one told all, the earlier one brings nothing back
            List<OrderNews.Line> e = HearNew(500, 6);
            JObject five = Write("Five.");
            List<OrderNews.Line> f = HearNew(600, 6);
            JObject six = Write("Six.");
            Answer(Number(six));
            List<OrderNews.Line> g = HearNew(700, 3);
            Answer(Number(five));
            _check(Since(g) == null, "lieutenant.news-answered: the later message answered first, the earlier one after it: only the news since is left (" + (Since(g) ?? "so it is") + ")");
            Answer(Number(six));
            _check(Since(g) == null, "lieutenant.news-answered: the same answer's file read twice tells nothing new (" + (Since(g) ?? "so it is") + ")");
            // the same text again after it was told is news again
            List<OrderNews.Line> again = HearNew(700, 3);
            Answer(Number(Write("Seven.")));
            Hear(again);
            _check(Since(again) == null, "lieutenant.news-none-lost: the same words said again after they were told are news again (" + (Since(again) ?? "so they are") + ")");
            Answer(Number(Write("Eight.")));
            // an hour the helper has read as I press Enter, whose frame comes just after, while my message isn't written yet: it goes with this message or waits for the next one, but not neither
            At(_now + 1);
            List<OrderNews.Line> h = Make(800, 6), late = Make(900, 6);
            Hear(h);
            Background.Ask(() => { Lieutenant.Heard(late.Select(Told).ToList()); return true; }, 20000, out bool _);
            JObject nine;
            using (var gate = new ManualResetEventSlim(false))
            {
                Background.PostFirst("the helper is busy", () => gate.Wait(5000));
                Lieutenant.OnPlayerSays("Nine.");
                for (int i = 0; i < 20; i++) Background.DrainToUi(50);
                gate.Set();
                nine = Letter();
            }
            bool both = Wrong(nine, h, late) == null, first = Wrong(nine, h) == null;
            Answer(Number(nine));
            _check(both && Since() == null || first && Since(late) == null, "lieutenant.news-none-lost: news that comes in the very moment I write goes with that message or waits for the next (the message " + (both ? "has it" : first ? "hasn't" : "is wrong: " + Wrong(nine, h)) + "; after its answer "
                   + (Since() == null ? "none waits" : Since(late) == null ? "it waits" : Since(late)) + ")");
        }

        private void NoAnswer()
        {
            List<OrderNews.Line> a = HearNew(100, 6);
            int n = Number(Write("One."));
            string f = Path.Combine(_dir, "chat-" + n + ".json");
            File.WriteAllText(f, "{\"chat\": " + n + ", \"say\": \"As you");
            bool read = Lieutenant.ReadAnswer(f, "player_k", out string _);
            Quiet();
            _check(!read && Since(a) == null, "lieutenant.news-answered: an answer that can't be read tells nothing (" + (Since(a) ?? "it all still waits") + ")");
            Answer(n + 50);
            _check(Since(a) == null, "lieutenant.news-answered: nor does an answer to a message never sent (" + (Since(a) ?? "it all still waits") + ")");
            Answer(n, "\"failed\": true");
            _check(Since(a) == null, "lieutenant.news-answered: nor the word that a call failed, for then nothing was read (" + (Since(a) ?? "it all still waits") + ")");
            JObject two = Write("Two.");
            _check(Wrong(two, a) == null, "lieutenant.news-answered: so the next message brings it (" + (Wrong(two, a) ?? "so it does") + ")");
            // an answer with nothing to say is an answer
            f = Path.Combine(_dir, "chat-" + Number(two) + ".json");
            File.WriteAllText(f, "{\"chat\": " + Number(two) + ", \"say\": \"\"}");
            Lieutenant.ReadAnswer(f, "player_k", out string _);
            Quiet();
            _check(Since() == null, "lieutenant.news-answered: an answer that says nothing is one all the same (" + (Since() ?? "none waits") + ")");
        }

        private void WakesNobody()
        {
            List<OrderNews.Line> a = Enumerable.Range(100, 40).Select(i => NewsTexts.Line(_now, NewsTexts.Besieged(NewsTexts.Place(i), NewsTexts.Lord(i)), NewsTexts.Lord(i), NewsTexts.Place(i))).ToList();
            Hear(a);
            Clock();
            JObject woken = Letter();
            _check(woken == null, "lieutenant.news-no-new-right: forty grave things in an hour, no message waiting: nobody is woken (" + Seen(woken) + ")");
            JObject chat = Write("One.");
            Hear(a.Take(3));
            Answer(Number(chat));
            Clock();
            woken = Letter();
            _check(woken == null, "lieutenant.news-no-new-right: nor by grave news that came while it was answering, once it has answered (" + Seen(woken) + ")");
            for (int i = 0; i < 5; i++) { At(_now + 1); Hear(a.Skip(i).Take(4)); }
            woken = Letter();
            _check(woken == null, "lieutenant.news-no-new-right: nor by five hours of it on end (" + Seen(woken) + ")");
        }

        /// <summary>An order the game refuses wakes my lieutenant: its message, with the news this one brings while the order waits for the clock.</summary>
        private JObject Refuse(Func<List<OrderNews.Line>> meanwhile, out List<OrderNews.Line> came)
        {
            int n = Number(Write("Give them gold."));
            Answer(n, Gives(Gift("ruler", "lord_nobody", 1000)));
            came = meanwhile();
            Clock();
            return Letter();
        }

        private void AWake()
        {
            JObject woken = Refuse(() => HearNew(100, 9), out List<OrderNews.Line> a);
            _check(Woken(woken) && Wrong(woken, a) == null, "lieutenant.news-none-lost: every message brings it, also one an order the game refused has written (" + (Woken(woken) ? Wrong(woken, a) ?? News(woken).Count + " lines" : Seen(woken)) + ")");
            List<OrderNews.Line> b = HearNew(200, 4);
            Answer(Number(woken), Gives(Goto("lord_girion")));
            Quiet();
            _check(Lieutenant.WaitingOrders == 0 && Lieutenant.ProposalWords().Length > 0, "lieutenant.news-no-new-right: a wake with grave news in it gives no order: what it would do is a proposal (" + Lieutenant.WaitingOrders + " orders wait for the clock)");
            _check(Since(b) == null, "lieutenant.news-answered: a wake's answer tells what the wake held, and not what came after it (" + (Since(b) ?? "so it does") + ")");
            JObject chat = Write("Go on.");
            _check(Wrong(chat, b) == null, "lieutenant.news-answered: and my next words bring the rest (" + (Wrong(chat, b) ?? "so they do") + ")");
            // words from a battle, and words left in a file for a load, are messages like any other
            Answer(Number(chat));
            List<OrderNews.Line> c = HearNew(300, 8);
            Lieutenant.OnPlayerSays("From the field.", false, true);
            JObject field = Letter();
            _check(Wrong(field, c) == null, "lieutenant.news-none-lost: also one I wrote in a battle (" + (Wrong(field, c) ?? "so it does") + ")");
            Lieutenant.OnPlayerSays("From a file.", true);
            JObject file = Letter();
            _check(Wrong(file, c) == null, "lieutenant.news-none-lost: and one left in a file for a load (" + (Wrong(file, c) ?? "so it does") + ")");
        }

        /// <summary>Forty times I say something and am answered, with so much news of each hour between; the message after that.</summary>
        private JObject Talk(int news)
        {
            for (int i = 0; i < 40; i++)
            {
                At(112000 + i * 2);
                if (news > 0) Hear(Make(1000 + i * news, news));
                Answer(Say("Word " + i + " of mine: send nobody to Torndal."));
            }
            At(112100);
            if (news > 0) Hear(Make(50000, 3000));
            return Write("The last word.");
        }

        private void MyWords()
        {
            JObject without = Talk(0);
            NewGame();
            JObject with = Talk(75);
            List<string> a = Past(without), b = Past(with);
            _check(a.Count == 60 && a.Any(l => l.Contains("Word 39 of mine")) && a.Any(l => l.Contains("Word 10 of mine")), "contract On the way: without any news the message holds the last sixty lines of our talk (" + a.Count + ")");
            _check(a.SequenceEqual(b), "contract On the way: with 6,000 pieces of news between my words and before the last of them, it holds the very same (" + b.Count + " lines, " + b.Count(l => l.Contains("of mine")) + " words of mine; the first other one: "
                   + NewsTexts.Short(b.FirstOrDefault(l => !a.Contains(l))) + ")");
            string news = b.FirstOrDefault(l => PlacesIn(l).Any());
            _check(news == null, "contract On the way: the history holds no order news any more (" + NewsTexts.Short(news) + ")");
            string wrong = Wrong(with, Make(50000, 3000));
            _check(wrong == null, "lieutenant.news-none-lost: and the 3,000 pieces since its last answer stand beside it, each accounted for (" + (wrong ?? "all of them") + ")");
            string whole = Whole();
            _check(Enumerable.Range(0, 40).All(i => whole.Contains("Word " + i + " of mine")), "contract On the way: the whole of our talk stands in conversation.txt beside the news");
        }

        private void MyWindow()
        {
            var log = new List<string>();
            Action<InformationMessage> hears = m => log.Add(m.Information ?? "");
            InformationManager.DisplayMessageInternal += hears;
            try
            {
                List<string> Shown(IEnumerable<OrderNews.Line> news, out List<string> said)
                {
                    log.Clear();
                    int had = Window().Count;
                    At(_now + 1);
                    Hear(news);
                    said = log.ToList();
                    return Window().Skip(had).ToList();
                }
                string P(int i) => NewsTexts.Place(i);
                OrderNews.Line Besieged(int i) => NewsTexts.Line(_now, NewsTexts.Besieged(P(i), NewsTexts.Lord(i)), NewsTexts.Lord(i), P(i));
                // small matter of every kind
                string at = "Tabadab";
                var small = new[] { NewsTexts.Waited("Lek", at), NewsTexts.Stayed("Lek", at), NewsTexts.Rested("Lek", at), NewsTexts.Hungry("Lek", at), "Lek reached " + at + "." }.Select(t => NewsTexts.Line(_now, t, "Lek", at))
                    .Concat(new[] { NewsTexts.Line(_now, NewsTexts.Supplied("Lek", at), "Lek", null, "order_ended") }).ToList();
                List<string> window = Shown(small, out List<string> said);
                _check(window.Count == 0 && said.Count == 0, "lieutenant.news-for-me: small matter and orders that are done show in neither my window nor the message log (" + NewsTexts.Few(window.Concat(said)) + ")");
                // three grave things among it, and four
                window = Shown(small.Concat(Enumerable.Range(1, 3).Select(Besieged)), out said);
                bool Three(List<string> lines) => lines.Count == 3 && Enumerable.Range(1, 3).All(i => lines.Any(l => NewsTexts.Has(l, P(i)))) && !lines.Any(l => l.Contains(at));
                _check(Three(window), "lieutenant.news-for-me: three grave things at one time are three lines in my window, and nothing else is (" + NewsTexts.Few(window) + ")");
                _check(Three(said), "lieutenant.news-for-me: and in the game's message log (" + NewsTexts.Few(said) + ")");
                window = Shown(small.Concat(Enumerable.Range(10, 12).Select(Besieged)), out said);
                int left = 12 - Enumerable.Range(10, 12).Count(i => window.Any(l => NewsTexts.Has(l, P(i))));
                _check(window.Count <= 3 && window.Count > 0 && said.Count == window.Count && NewsTexts.Says(window.Last(), left), "lieutenant.news-my-lines: twelve grave things at one time are at most three lines, the last of which counts the other " + left + " (" + NewsTexts.Few(window) + ")");
                // the next time has its own three
                window = Shown(Enumerable.Range(30, 3).Select(Besieged), out said);
                _check(window.Count == 3, "lieutenant.news-my-lines: the limit is for what comes at one time: the next hour, by itself, shows its three again (" + window.Count + ")");
                // on fast-forward forty hours come at one time, the relief the oldest of it
                window = Shown(Enumerable.Range(100, 40).Select(i => { OrderNews.Line l = Besieged(i); l.Hours = _now + i - 100; return l; }).Concat(new[] { NewsTexts.Line(_now - 5, NewsTexts.Relief(P(150)), "Lek", P(150)) }), out said);
                _check(window.Count > 0 && window.Count <= 3 && said.Count == window.Count && NewsTexts.Has(window[0], P(150)), "lieutenant.news-my-lines: forty hours of grave news at one time are at most three lines, and the relief, the oldest, is the first (" + window.Count + " and " + said.Count + ": " + NewsTexts.Few(window, 3) + ")");
                // long lines, of 900 letters each: the last still says how many more there are, at its end
                window = Shown(Enumerable.Range(160, 9).Select(i => NewsTexts.Line(_now, NewsTexts.Decide(P(i)), NewsTexts.Lord(i), P(i))), out said);
                left = 9 - Enumerable.Range(160, 9).Count(i => window.Any(l => NewsTexts.Has(l, P(i))));
                _check(window.Count > 0 && window.Count <= 3 && NewsTexts.Says(window.Last(), left) && said.Count == window.Count && NewsTexts.Says(said.Last(), left), "lieutenant.news-for-me: nine storms to decide on, each a long line: the last line in window and log still counts the other " + left
                       + " (" + (window.Count == 0 ? "no line" : "it ends: ..." + window.Last().Substring(Math.Max(0, window.Last().Length - 90))) + ")");
                // 35 lords warn of one relief
                window = Shown(Enumerable.Range(0, 35).Select(i => NewsTexts.Line(_now, NewsTexts.Relief(P(50)), NewsTexts.Lord(i), P(50))), out said);
                _check(window.Count == 1 && said.Count == 1 && NewsTexts.Has(window[0], P(50)), "lieutenant.news-for-me: one relief that 35 lords warn of is one line, drawn together (" + window.Count + " and " + said.Count + ")");
                // my words, the answers and what a watch turns up look as before
                Answer(Say("How do we stand?"));
                _check(Window().Any(l => l.Contains("How do we stand?")) && Window().Any(l => l.Contains("As you say.")), "lieutenant.window: my words and its answers stand in the window as before");
                // after a load the small matter is still none of mine
                JObject save = Save();
                Load(save);
                string shown = Window().FirstOrDefault(l => l.Contains(at));
                _check(shown == null && Window().Any(l => l.Contains("How do we stand?")), "lieutenant.news-for-me: and after a load the window has our talk and no small matter (" + NewsTexts.Short(shown) + ")");
            }
            finally { InformationManager.DisplayMessageInternal -= hears; }
        }

        /// <summary>A watch of my lieutenant's that follows the lords from this number on, forty of them (and only this watch).</summary>
        private void Follow(int from = 0, string name = "east_guard", bool alone = true) => Background.Ask(() =>
        {
            var w = new Watch { Name = name, Since = _now, Until = _now + 200 };
            foreach (int i in Enumerable.Range(from, 40)) { w.Follow.Add("hero_" + i); w.FollowParties.Add(NewsTexts.Party(NewsTexts.Lord(i))); }
            if (alone) _agent.Watches.Clear();
            _agent.Watches.Add(w);
            return true;
        }, 20000, out bool _);

        private static List<string> Turned(JObject chat) => (chat?["watch_news"] as JArray ?? new JArray()).Select(x => (string)x).ToList();
        /// <summary>How many of these places stand in none of the lines.</summary>
        private static int Missing(IEnumerable<string> lines, IEnumerable<int> places) { List<string> all = lines.ToList(); return places.Count(i => !all.Any(l => NewsTexts.Has(l, NewsTexts.Place(i)))); }
        private static OrderNews.Line Siege(int i, double hours) => NewsTexts.Line(hours, NewsTexts.Besieged(NewsTexts.Place(i), NewsTexts.Lord(i)), NewsTexts.Lord(i), NewsTexts.Place(i));
        private static OrderNews.Line Wait(int i, double hours) => NewsTexts.Line(hours, NewsTexts.Waited(NewsTexts.Lord(i), NewsTexts.Place(i), "35 of 36"), NewsTexts.Lord(i), NewsTexts.Place(i));

        private void AWatch()
        {
            var log = new List<string>();
            Action<InformationMessage> hears = m => log.Add(m.Information ?? "");
            InformationManager.DisplayMessageInternal += hears;
            try
            {
                Follow();
                // nine things of followed lords, one of them grave and the last; and beside them seven of lords no watch follows, four of them grave
                At(_now + 1);
                List<OrderNews.Line> news = Enumerable.Range(0, 9).Select(i => i == 8 ? Siege(i, _now) : Wait(i, _now)).ToList(), others = Enumerable.Range(60, 7).Select(i => i < 64 ? Siege(i, _now) : Wait(i, _now)).ToList();
                int had = Window().Count;
                Hear(news.Take(4).Concat(others).Concat(news.Skip(4)));
                List<string> window = Window().Skip(had).ToList();
                JObject woken = Letter();
                List<string> told = Turned(woken);
                _check(Woken(woken), "lieutenant.news-watched: the order news of lords whom a watch follows wakes my lieutenant as before (" + Seen(woken) + ")");
                int left = Missing(told, Enumerable.Range(0, 9));
                _check(told.Count > 0 && told.Where(l => PlacesIn(l).Any()).All(l => l.Contains("east_guard")) && (left == 0 || NewsTexts.Accounts(told.Last(), left)), "lieutenant.news-watched: nine things of theirs, told as that watch's: what isn't shown is counted, not the first four only (" + left + " of 9 not shown: " + NewsTexts.Few(told, 9) + ")");
                _check(told.Count > 0 && NewsTexts.Has(told[0], NewsTexts.Place(8)), "lieutenant.news-watched: the gravest first (" + NewsTexts.Short(told.FirstOrDefault()) + ")");
                // not a second time beside it
                string beside = News(woken).FirstOrDefault(l => PlacesIn(l).Any(p => Enumerable.Range(0, 9).Select(NewsTexts.Place).Contains(p)));
                _check(beside == null, "lieutenant.news-watched: it doesn't stand among the order news a second time (" + NewsTexts.Short(beside) + ")");
                _check(Wrong(woken, others) == null, "lieutenant.news-none-lost: which holds the news of the other lords, all of it (" + (Wrong(woken, others) ?? "just that") + ")");
                _check(Since(others) == null, "contract Lieutenant.NewsSince: and so does NewsSince (" + (Since(others) ?? "just that") + ")");
                // what I see of it
                // the line that counts the rest may stand for all watches together, without the name of one
                List<string> ofWatch = window.Where(l => l.IndexOf("watch", StringComparison.OrdinalIgnoreCase) >= 0 || PlacesIn(l).Any(p => Enumerable.Range(0, 9).Select(NewsTexts.Place).Contains(p))).ToList(), ofOthers = window.Except(ofWatch).ToList();
                _check(ofWatch.Count > 0 && ofWatch.Count <= 3, "lieutenant.news-watched: I see no more lines of a watch's order news at one time than of other grave news, three (" + ofWatch.Count + ": " + NewsTexts.Few(ofWatch, 9) + ")");
                _check(ofWatch.Count > 0 && NewsTexts.Has(ofWatch[0], NewsTexts.Place(8)), "lieutenant.news-watched: and the gravest first there too (" + NewsTexts.Short(ofWatch.FirstOrDefault()) + ")");
                left = Missing(ofWatch, Enumerable.Range(0, 9));
                _check(left == 0 || ofWatch.Count > 0 && NewsTexts.Says(ofWatch.Last(), left), "lieutenant.news-watched: told in the same way, so the last line says how many more there are (" + left + ": " + NewsTexts.Short(ofWatch.LastOrDefault(), 400) + ")");
                _check(ofOthers.Count == 3 && ofOthers.All(l => Enumerable.Range(60, 4).Any(i => NewsTexts.Has(l, NewsTexts.Place(i))) || NewsTexts.Accounts(l, 1) || NewsTexts.Accounts(l, 2)), "lieutenant.news-my-lines: beside it the four grave things of other lords have a limit of their own: three lines (" + ofOthers.Count + ": " + NewsTexts.Few(ofOthers, 4) + ")");
                _check(log.Count == window.Count, "lieutenant.news-watched: and the game's message log has just the lines of my window (" + log.Count + " and " + window.Count + ")");
                // in no later message either: not in the one I write before it has answered (but as the watch's), and after its answer in none
                JObject chat = Write("What is it?");
                _check(Turned(chat).Count == told.Count && Missing(Turned(chat), new[] { 8 }) == 0 && Wrong(chat, others) == null, "lieutenant.news-answered: not answered, it comes again with my words, as the watch's news and only so (" + Turned(chat).Count + " lines; beside it: " + (Wrong(chat, others) ?? "the others' news") + ")");
                Answer(Number(woken));
                Answer(Number(chat));
                JObject more = Letter();
                _check(more == null, "lieutenant.news-watched: answered, it isn't woken by the same news again (" + Seen(more) + ")");
                chat = Write("Go on.");
                string again = Turned(chat).Concat(News(chat)).Concat(Past(chat)).FirstOrDefault(l => PlacesIn(l).Any());
                _check(again == null, "contract On the way: after its answer no part of the message has it, nor its history, which holds no order news (" + NewsTexts.Short(again) + ")");
                string whole = Whole();
                _check(news.Concat(others).All(l => NewsTexts.Has(whole, l.Text)), "contract On the way: all of it stands word for word in conversation.txt, the followed lords' too (" + news.Concat(others).Count(l => NewsTexts.Has(whole, l.Text)) + " of 16)");
                Answer(Number(chat));
                // on fast-forward: seventy hours of it at one time
                At(_now + 1);
                had = Window().Count;
                Hear(Enumerable.Range(0, 36).Select(i => i % 3 == 0 ? Siege(i, _now + 2 * i) : Wait(i, _now + 2 * i)));
                window = Window().Skip(had).ToList();
                told = Turned(woken = Letter());
                left = Missing(told, Enumerable.Range(0, 36));
                _check(window.Count > 0 && window.Count <= 3, "lieutenant.news-watched: seventy hours of it at one time are at most three lines for me (" + window.Count + ")");
                _check(Woken(woken) && (left == 0 || NewsTexts.Accounts(told.Last(), left)) && Missing(told, Enumerable.Range(0, 36).Where(i => i % 3 == 0)) == 0, "lieutenant.news-watched: and in the message none is lost, the twelve grave ones shown (" + told.Count + " lines, " + left + " only counted)");
                if (woken != null) Answer(Number(woken));
                Letter();
                // a lord two watches follow is told once
                Follow(20, "river_men", false);
                At(_now + 1);
                Hear(new[] { Siege(30, _now) });
                woken = Letter();
                _check(Woken(woken) && Turned(woken).Count(l => NewsTexts.Has(l, NewsTexts.Place(30))) == 1 && News(woken).Count == 0, "lieutenant.news-watched: news of a lord two watches follow comes once (" + NewsTexts.Few(Turned(woken).Concat(News(woken))) + ")");
                if (woken != null) Answer(Number(woken));
                Letter();
                // a lord it follows arrives as ordered: that woke it before, and does still
                At(_now + 1);
                Hear(new[] { NewsTexts.Line(_now, NewsTexts.Arrived(NewsTexts.Lord(3), "Tabadab"), NewsTexts.Lord(3), null, "order_arrived") });
                woken = Letter();
                _check(Woken(woken) && Turned(woken).Any(l => l.Contains("Tabadab")) && News(woken).Count == 0, "lieutenant.news-watched: a followed lord who arrives as ordered wakes it as before (" + Seen(woken) + ")");
                if (woken != null) Answer(Number(woken));
                Letter();
                // lords it doesn't follow
                Hear(Enumerable.Range(80, 5).Select(i => Siege(i, _now)));
                woken = Letter();
                _check(woken == null, "lieutenant.news-no-new-right: grave news of lords no watch follows wakes nobody, watches or not (" + Seen(woken) + ")");
            }
            finally { InformationManager.DisplayMessageInternal -= hears; }
        }

        /// <summary>
        /// A fight at a camp of ours, in the game's three wordings, among newer news of other kinds: it leads the message and what I see, also after a load. The game's side marks it
        /// (Trigger.News = "camp_attacked", where there is such a field); without the mark its beginning tells it.
        /// </summary>
        private void CampAttacked()
        {
            FieldInfo mark = typeof(Trigger).GetField("News", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            string camp = NewsTexts.Place(700);
            void Try(string how, string text, bool marked)
            {
                NewGame();
                At(_now + 1);
                var it = new Trigger { Hours = _now - 3, Kind = "tool", Text = text, Party = NewsTexts.Party(NewsTexts.Lord(700)), Place = NewsTexts.Id(camp) };
                if (marked) mark.SetValue(it, "camp_attacked");
                List<Trigger> hour = Make(0, 12).Select(Told).Concat(new[] { it, Told(NewsTexts.Line(_now, NewsTexts.Holds(NewsTexts.Lord(701), NewsTexts.Place(701)), NewsTexts.Lord(701), NewsTexts.Place(701))) }).ToList();
                int had = Window().Count;
                Background.Ask(() => { Lieutenant.Heard(hour); return true; }, 60000, out bool _);
                Quiet();
                List<string> window = Window().Skip(had).ToList();
                JObject woken = Letter(), chat = Write("How do we stand?");
                bool leads = News(chat).Count > 0 && NewsTexts.Has(News(chat)[0], camp), seen = window.Count > 0 && window.Count <= 3 && NewsTexts.Has(window[0], camp);
                Load(Save());
                JObject after = Write("And now?");
                bool again = News(after).Count > 0 && NewsTexts.Has(News(after)[0], camp);
                _check(leads, "lieutenant.news-grave: a camp of ours attacked, " + how + ": the first line of the message, before a storm held and places besieged, which are newer (" + NewsTexts.Short(News(chat).FirstOrDefault()) + ")");
                _check(seen, "lieutenant.news-for-me: " + how + ": the first line of what I see (" + NewsTexts.Few(window, 3) + ")");
                _check(again, "lieutenant.news-answered: " + how + ": and not answered, it leads the first message after a load too (" + NewsTexts.Short(News(after).FirstOrDefault()) + ")");
                _check(woken == null, "lieutenant.news-no-new-right: " + how + ": order news alone wakes nobody (" + Seen(woken) + ")");
            }
            string[] wordings = { "struck", "the defenders come out", "the storm turned into a battle" };
            for (int i = 0; i < 3; i++)
            {
                Try(wordings[i] + ", told by its beginning", NewsTexts.CampAttacked[i](camp), false);
                if (mark != null) Try(wordings[i] + ", marked", NewsTexts.CampAttacked[i](camp), true);
            }
            if (mark != null) Try("marked, in words nobody knows", "Before the walls of " + camp + " our men fight for their lives.", true);
        }

        /// <summary>
        /// Which of the other kinds the game's side marks (Trigger.News) are grave: a siege or a gathering given up by its limit, a relief that asks, a storm that hasn't begun, a lord who left a
        /// camp for hunger, a lord lost. An order that hasn't begun, an army that went home after standing ready and a storm that has begun aren't. Told in words that say nothing of it, so the mark alone decides; where there is no such
        /// field, there is nothing to ask.
        /// </summary>
        private void MarkedKinds()
        {
            FieldInfo mark = typeof(Trigger).GetField("News", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (mark == null) return;
            foreach ((string kind, bool grave) in new[] { ("pulled_back", true), ("gather_broken_off", true), ("relief_asks", true), ("storm_not_begun", true), ("hungry_home", true), ("lord_lost", true),
                                                                 ("not_begun", false), ("went_home", false), ("storm_begun", false) })
            {
                NewGame();
                At(_now + 1);
                string place = NewsTexts.Place(710);
                var it = new Trigger { Hours = _now - 3, Kind = "tool", Text = "Word from " + NewsTexts.Lord(710) + " at " + place + ".", Party = NewsTexts.Party(NewsTexts.Lord(710)), Place = NewsTexts.Id(place) };
                mark.SetValue(it, kind);
                List<Trigger> hour = Enumerable.Range(0, 4).Select(i => Told(Wait(i, _now))).Concat(new[] { it }).ToList();
                int had = Window().Count;
                Background.Ask(() => { Lieutenant.Heard(hour); return true; }, 60000, out bool _);
                Quiet();
                List<string> window = Window().Skip(had).ToList(), lines = News(Write("How do we stand?"));
                bool seen = window.Any(l => NewsTexts.Has(l, place)), leads = lines.Count > 0 && NewsTexts.Has(lines[0], place), there = lines.Any(l => NewsTexts.Has(l, place));
                _check(there && (grave ? seen && leads : !seen && !leads), "lieutenant.news-grave: marked " + kind + " it is " + (grave ? "grave: I see it, and it leads four newer small things in the message" : "not grave: I don't see it, and it stands behind four newer small things") + " ("
                       + (seen ? "seen" : "not seen") + ", " + (leads ? "first" : there ? "not first" : "not there at all") + " of " + lines.Count + ")");
                // news is as grave after a load as before it
                Load(Save());
                lines = News(Write("And now?"));
                leads = lines.Count > 0 && NewsTexts.Has(lines[0], place);
                _check(lines.Any(l => NewsTexts.Has(l, place)) && leads == grave, "lieutenant.news-answered: marked " + kind + " and not answered, it is as " + (grave ? "grave" : "small") + " after a load as before (" + (leads ? "first" : "not first") + " of " + lines.Count + ")");
            }
        }

        /// <summary>A watch's order news that wasn't answered comes back with the save that has it: once, as the watch's news or as order news.</summary>
        private void WatchAndLoad()
        {
            string Once(JObject chat, IEnumerable<int> places)
            {
                List<int> all = places.ToList();
                List<string> watch = Turned(chat), beside = News(chat);
                string twice = all.Select(NewsTexts.Place).FirstOrDefault(p => watch.Any(l => NewsTexts.Has(l, p)) && beside.Any(l => NewsTexts.Has(l, p)));
                int left = Missing(watch.Concat(beside), all);
                return twice != null ? twice + " stands in both" : left > 0 ? left + " of " + all.Count + " not there" : null;
            }
            Follow();
            At(_now + 1);
            List<OrderNews.Line> news = Enumerable.Range(0, 6).Select(i => i < 2 ? Siege(i, _now) : Wait(i, _now)).ToList(), others = Enumerable.Range(60, 3).Select(i => Siege(i, _now)).ToList();
            Hear(news.Concat(others));
            JObject woken = Letter();
            JObject save = Save("NOT ANSWERED");
            if (woken != null) Answer(Number(woken));
            JObject answered = Save("ANSWERED");
            Load(save);
            JObject by = Letter(), chat = by ?? Write("Where were we?");
            string wrong = Once(chat, Enumerable.Range(0, 6).Concat(Enumerable.Range(60, 3)));
            _check(wrong == null, "lieutenant.news-answered: a watch's order news nobody had answered at the save: the first message after its load has it, in exactly one place, beside the other lords' (" + (wrong ?? Turned(chat).Count + " lines of watches, " + News(chat).Count + " of order news") + ")");
            _check(Missing(News(chat), Enumerable.Range(60, 3)) == 0, "lieutenant.news-answered: the other lords' news as order news (" + NewsTexts.Few(News(chat), 3) + ")");
            Answer(Number(chat));
            chat = Write("And now?");
            string again = Turned(chat).Concat(News(chat)).Concat(Past(chat)).FirstOrDefault(l => PlacesIn(l).Any());
            _check(again == null, "lieutenant.news-answered: answered in the loaded game, it doesn't come again (" + NewsTexts.Short(again) + ")");
            Load(answered);
            chat = Letter() ?? Write("And here?");
            again = Turned(chat).Concat(News(chat)).FirstOrDefault(l => PlacesIn(l).Any());
            _check(again == null, "lieutenant.news-answered: a save made after the wake was answered: none of it comes again (" + NewsTexts.Short(again) + ")");
            // told in the game I left, and that save loaded a second time: there it was never answered
            Load(save);
            chat = Letter() ?? Write("Once more.");
            wrong = Once(chat, Enumerable.Range(0, 6).Concat(Enumerable.Range(60, 3)));
            _check(wrong == null, "lieutenant.news-answered: and the first save, loaded a second time, brings it again (" + (wrong ?? "once, all of it") + ")");
        }

        /// <summary>One order after another: the next one is refused when the lord's own is over (contract proposals.md, "One refused later").</summary>
        private void RefusedLater()
        {
            bool Its(string l) => l.IndexOf("Girion", StringComparison.OrdinalIgnoreCase) >= 0 && l.Contains("refused");
            Action<BannerlordAgents.Tools.ToolOrder, JObject> kept = BannerlordAgents.Tools.Runner.NextSink;
            BannerlordAgents.Tools.Runner.NextSink = (o, next) => { };
            void Hour(double at) { Background.Ask(() => { Brain.OnHour(Picture("player_k", "lord_girion", "castle_mine", at)); return true; }, 20000, out bool _); Quiet(); }
            try
            {
                Hour(112000);
                Answer(Number(Write("How do we stand?")));
                int had = Window().Count;
                Orders.MoveThen("lord_girion", "player_k", "agent", 7, JObject.Parse("{\"do\": \"goto\", \"at\": \"castle_nowhere\"}"));
                Clock();
                Hour(112001);
                JObject chat = Letter();
                _check(chat == null, "lieutenant.news-no-new-right: a next order refused later wakes nobody (" + Seen(chat) + ")");
                chat = Write("And now?");
                List<string> its = News(chat).Where(Its).ToList();
                _check(its.Count == 1, "contract One refused later: my next words bring it, once, among the order news (" + NewsTexts.Few(News(chat)) + ")");
                string past = Past(chat).FirstOrDefault(l => l.Contains("refused"));
                _check(past == null, "contract One refused later: and no longer as a line of the history (" + NewsTexts.Short(past) + ")");
                List<string> window = Window().Skip(had).Where(Its).ToList();
                _check(window.Count == 1, "lieutenant.news-for-me: an order that failed is grave, so I see it, once (" + NewsTexts.Few(window) + ")");
            }
            finally { BannerlordAgents.Tools.Runner.NextSink = kept; }
        }

        private void ALoad()
        {
            // told: held by a message that was answered. Not told: what came after that message, before its answer and after it
            List<OrderNews.Line> a = HearNew(100, 7);
            At(_now + 1);
            JObject one = Write("One.");
            List<OrderNews.Line> b = HearNew(200, 8);
            At(_now + 1);
            Answer(Number(one));
            List<OrderNews.Line> c = HearNew(300, 40);
            List<string> before = OrderNews.ForLieutenant(Lieutenant.NewsSince());
            JObject save = Save();
            Load(save);
            _check(Since(b, c) == null, "lieutenant.news-answered: over a load what my lieutenant was told stays told, and what came after that message, also before its answer, still waits (" + (Since(b, c) ?? "just that") + ")");
            JObject two = Write("Two.");
            _check(Wrong(two, b, c) == null, "lieutenant.news-none-lost: the first message after the load brings it (" + (Wrong(two, b, c) ?? "all of it") + ")");
            _check(News(two).SequenceEqual(before), "lieutenant.news-together: drawn together as before the load, with its lords, hours and count (" + NewsTexts.Few(News(two).Except(before), 2) + " where there was " + NewsTexts.Few(before.Except(News(two)), 2) + ")");
            // loaded again before that message has its answer, and once more
            Load(save);
            Load(save);
            _check(Since(b, c) == null, "lieutenant.news-answered: loaded twice more, with a message unanswered between: still the same (" + (Since(b, c) ?? "just that") + ")");
            Answer(Number(two));
            _check(Since(b, c) == null, "lieutenant.news-answered: an answer to a message of the game I left tells nothing here (" + (Since(b, c) ?? "it still waits") + ")");
            JObject three = Write("Three.");
            Answer(Number(three));
            List<OrderNews.Line> d = HearNew(400, 3);
            Load(Save());
            _check(Since(d) == null, "lieutenant.news-answered: told in the loaded game, saved and loaded: only the news since is left (" + (Since(d) ?? "just that") + ")");
            Answer(Number(Write("Four.")));
            Load(Save());
            _check(Since() == null, "lieutenant.news-answered: everything told, then a load: nothing is told again (" + (Since() ?? "none waits") + ")");
            JObject four = Write("Five.");
            _check(Wrong(four) == null, "lieutenant.news-answered: nor in the message after it (" + (Wrong(four) ?? "none") + ")");
            // told after the save, in the game I left: the same save loaded again has it still untold
            NewGame();
            a = HearNew(450, 5);
            save = Save();
            Answer(Number(Write("One more.")));
            Load(save);
            _check(Since(a) == null, "lieutenant.news-answered: heard, saved, and only then answered: the save has it untold, and a load brings it back (" + (Since(a) ?? "just that") + ")");
            Answer(Number(Write("Again.")));
            _check(Since() == null, "lieutenant.news-answered: told in the loaded game too (" + (Since() ?? "none waits") + ")");
            Load(save);
            _check(Since(a) == null, "lieutenant.news-answered: and the same save loaded a second time brings it back once more, for in that game nobody answered (" + (Since(a) ?? "just that") + ")");
            // a message nobody answered before the save
            NewGame();
            a = HearNew(500, 9);
            Write("Six.");
            b = HearNew(600, 3);
            Load(Save());
            _check(Since(a, b) == null, "lieutenant.news-answered: a message sent and not answered at the save: all its news still waits after the load (" + (Since(a, b) ?? "all of it") + ")");
            // very much of it
            NewGame();
            a = HearNew(1000, 3000);
            Load(Save());
            four = Write("Seven.");
            _check(Wrong(four, a) == null, "lieutenant.news-none-lost: 3,000 pieces nobody was told of, over a load (" + (Wrong(four, a) ?? "all accounted for") + ")");
            // the same warning from 35 lords, two days apart and with other numbers
            NewGame();
            a = Enumerable.Range(0, 35).Select(i => NewsTexts.Line(_now, NewsTexts.Relief("Tabadab", "23,400", "51"), NewsTexts.Lord(i), "Tabadab")).ToList();
            Hear(a);
            At(_now + 48);
            b = Enumerable.Range(0, 20).Select(i => NewsTexts.Line(_now, NewsTexts.Relief("Tabadab"), NewsTexts.Lord(i), "Tabadab")).ToList();
            Hear(b);
            Load(Save());
            List<OrderNews.Group> groups = OrderNews.Together(Lieutenant.NewsSince());
            _check(groups.Count == 1 && groups[0].Count == 55 && NewsTexts.Numbers(groups[0].Text).Contains("19156"), "lieutenant.news-together: the same warning from 35 lords and two days later from 20 is still one for 55 after a load, with the newest numbers ("
                   + groups.Count + " lines, " + groups.Sum(g => g.Count) + " pieces: " + NewsTexts.Short(groups.FirstOrDefault()?.Text) + ")");
        }

        private void AnOlderSave()
        {
            JObject empty = Save("EMPTY");
            List<OrderNews.Line> a = HearNew(100, 9);
            At(_now + 1);
            JObject one = Write("One.");
            JObject asked = Save("ASKED");   // the message is sent, not answered
            List<OrderNews.Line> b = HearNew(200, 5);
            Answer(Number(one));
            JObject answered = Save("ANSWERED");
            Load(empty);
            _check(Since() == null, "lieutenant.news-answered: a save from before the news knows nothing of it: what was heard after a save stays with the game I left (" + (Since() ?? "none") + ")");
            JObject chat = Write("Here?");
            _check(Wrong(chat) == null && !News(chat).Concat(Past(chat)).Any(l => PlacesIn(l).Any()), "lieutenant.news-answered: and the message there brings none (" + (Wrong(chat) ?? "none") + ")");
            Load(asked);
            _check(Since(a) == null, "lieutenant.news-answered: a save made before the answer came: there it was never answered, so the news still waits, and only what had come by then (" + (Since(a) ?? "just that") + ")");
            List<OrderNews.Line> other = HearNew(300, 4);
            chat = Write("And here?");
            _check(Wrong(chat, a, other) == null, "lieutenant.news-none-lost: beside what comes there (" + (Wrong(chat, a, other) ?? "just that") + ")");
            Load(answered);
            _check(Since(b) == null, "lieutenant.news-answered: a later save of the first game: there it was answered, and only what came after the message waits (" + (Since(b) ?? "just that") + ")");
        }

        private void LoadAfterWake()
        {
            JObject woken = Refuse(() => HearNew(100, 9), out List<OrderNews.Line> a);
            At(_now + 1);
            List<OrderNews.Line> b = HearNew(200, 6);
            At(_now + 1);
            if (woken == null) { _check(false, "lieutenant.refused: an order the game refused wakes my lieutenant"); return; }
            Answer(Number(woken));
            List<OrderNews.Line> c = HearNew(300, 6);
            Load(Save());
            _check(Since(b, c) == null, "lieutenant.news-answered: a wake's message was answered, with no words of mine beside it: over a load too what it held is told, and what came after it waits (" + (Since(b, c) ?? "just that") + ")");
            // the wake unanswered at the save
            NewGame();
            woken = Refuse(() => HearNew(400, 9), out a);
            b = HearNew(500, 2);
            Load(Save());
            _check(Since(a, b) == null, "lieutenant.news-answered: and a wake nobody answered before the save told nothing (" + (Since(a, b) ?? "it all still waits") + ")");
        }

        private void AnotherGame()
        {
            List<OrderNews.Line> a = HearNew(100, 9);
            JObject one = Write("One.");
            string first = Bridge.CampaignId;
            JObject save = Save();
            NewGame();
            _check(Since() == null && Wrong(Write("Who are you?")) == null, "lieutenant.news-answered: another campaign knows nothing of it (" + (Since() ?? "none") + ")");
            List<OrderNews.Line> its = HearNew(200, 9);
            Bridge.CampaignId = first;
            Load(save);
            _check(Since(a) == null, "lieutenant.news-answered: and the first one, loaded again, has its own and nothing of the other (" + (Since(a) ?? "just that") + ")");
            Answer(Number(one));
            _check(Since(a) == null, "lieutenant.news-answered: nor does an answer that comes late from the game before (" + (Since(a) ?? "it still waits") + ")");
            // an hour of the game that is left, read by the helper just before the load and not yet shown
            NewGame();
            save = Save();
            At(_now + 1);
            List<OrderNews.Line> left = Make(300, 5);
            var log = new List<string>();
            Action<InformationMessage> hears = m => log.Add(m.Information ?? "");
            InformationManager.DisplayMessageInternal += hears;
            try
            {
                Background.Ask(() => { _agent.Latest = new Snapshot { LoadId = Bridge.LoadId, Hours = _now, Date = Text.When(_now) }; Lieutenant.Heard(left.Select(Told).ToList()); return true; }, 20000, out bool _);
                Load(save, atOnce: true);
            }
            finally { InformationManager.DisplayMessageInternal -= hears; }
            _check(Since() == null, "lieutenant.news-answered: news the helper read just before a load stays with the game that is left (" + (Since() ?? "none") + ")");
            string shown = log.Concat(Window()).FirstOrDefault(l => PlacesIn(l).Any());
            // the helper is still at that hour while the save is loaded, and comes to its news only then
            using (var at = new ManualResetEventSlim(false))
            using (var goOn = new ManualResetEventSlim(false))
            {
                Background.Post("an hour of the game that is left", () =>
                {
                    _agent.Latest = new Snapshot { LoadId = Bridge.LoadId, Hours = _now, Date = Text.When(_now) };
                    at.Set();
                    goOn.Wait(10000);
                    Lieutenant.Heard(left.Select(Told).ToList());
                });
                at.Wait(10000);
                Load(save, atOnce: true, meanwhile: goOn.Set);
            }
            _check(Since() == null, "lieutenant.news-answered: so does news the helper comes to while the save is being loaded (" + (Since() ?? "none") + ")");
            shown = shown ?? Window().FirstOrDefault(l => PlacesIn(l).Any());
            _check(shown == null, "lieutenant.news-for-me: and I am shown nothing of it in the loaded one (" + NewsTexts.Short(shown) + ")");
        }

        private void LoadLeavesAlone()
        {
            // what the game says of an order as it is given isn't order news, before a load and after it
            Asked(Gift("ruler", "lord_girion", 1000));
            List<string> receipts = Kept().Where(l => (string)l["k"] == "heard").Select(l => (string)l["t"]).ToList();
            string now = Since();
            Load(Save());
            _check(now == null && Since() == null, "contract On the way: what the game's receipts say of a gift that was given is no order news, also after a load (" + receipts.Count + " such lines kept: " + NewsTexts.Few(receipts, 1) + "; " + (now ?? Since() ?? "none taken for news") + ")");
            // a conversation from before the news was kept this way: lines with neither kind nor party
            NewGame();
            string talk = Path.Combine(Paths.Data(Bridge.CampaignId), "lieutenant"), old = NewsTexts.Stayed("Lek", "Tabadab");
            Directory.CreateDirectory(talk);
            Flush();
            File.AppendAllLines(Path.Combine(talk, "chat.jsonl"), new[] { ("you", "Hold on.", 40), ("lt", "As you say.", 40), ("heard", old, -1) }.Select(l => new JObject
            {
                ["load"] = "an-old-session", ["h"] = 111990, ["w"] = "2026-12-20T10:00:00.0000000+03:00", ["k"] = l.Item1, ["t"] = l.Item2, ["n"] = l.Item3 < 0 ? null : (JToken)l.Item3
            }).Select(o => { if (o["n"].Type == JTokenType.Null) o.Remove("n"); return o.ToString(Newtonsoft.Json.Formatting.None); }));
            LoadGame(new History { Save = "OLD", Found = "marked", Before = new List<HistoryStep> { new HistoryStep { Load = "an-old-session", Until = 111995 } } }, false, 111995);
            List<OrderNews.Line> a = HearNew(100, 4);
            JObject chat = Write("Still there?");
            _check(chat != null && a.All(l => News(chat).Any(n => NewsTexts.Has(n, l.Place.Substring("town_".Length)))) && Past(chat).Any(l => l.Contains("Hold on.")) && NewsTexts.Has(Whole(), old),
                   "contract On the way: a save from before this, whose news has neither kind nor party, loads: our talk is there, its news in conversation.txt, and new news comes as ever (" + Seen(chat) + ", " + News(chat).Count + " lines of news)");
        }

        /// <summary>News, my words, answers in any order, wakes, saves and loads by chance, held against a small count of my own of what must still wait.</summary>
        private void ByChance()
        {
            var r = new Random(1230);
            string wrong = null;
            int steps = 0, loads = 0, answers = 0, wakes = 0;
            for (int game = 0; game < 6 && wrong == null; game++)
            {
                NewGame();
                var waits = new List<OrderNews.Line>();                             // heard and not told
                var held = new SortedDictionary<int, List<OrderNews.Line>>();       // an unanswered message of this load: what it held
                var saves = new List<(JObject Note, List<OrderNews.Line> Waits)>();
                int next = 100000 * (game + 1) % 91000;
                var did = new List<string>();
                for (int step = 0; step < 45 && wrong == null; step++, steps++)
                {
                    At(_now + 1);
                    int what = r.Next(12);
                    if (what < 4)
                    {
                        int n = r.Next(5) == 0 ? r.Next(40, 400) : r.Next(1, 12);
                        waits.AddRange(HearNew(next, n));
                        next = (next + n) % 91000;
                        did.Add(n + " heard");
                    }
                    else if (what < 7)
                    {
                        JObject chat = Write("Word " + step + ".");
                        held[Number(chat)] = waits.ToList();
                        did.Add("said #" + Number(chat));
                        if (Wrong(chat, waits) is string w) wrong = "message: " + w;
                    }
                    else if (what < 9 && held.Count > 0)
                    {
                        int n = held.Keys.ElementAt(r.Next(held.Count));
                        Answer(n);
                        answers++;
                        did.Add("answered #" + n);
                        // it answers all before it too
                        foreach (OrderNews.Line l in held[n]) waits.Remove(l);
                        foreach (int k in held.Keys.Where(k => k <= n).ToList()) held.Remove(k);
                        if (Letter() is JObject by) wrong = "a message nobody wrote: " + Seen(by);
                    }
                    else if (what == 9 && held.Count == 0)
                    {
                        // an order refused wakes it, with what waits by then
                        JObject said = Write("Pay them.");
                        if (Wrong(said, waits) is string w) wrong = "message: " + w;
                        waits.Clear();
                        Answer(Number(said), Gives(Gift("ruler", "lord_nobody", 1000)));
                        int n = r.Next(0, 9);
                        if (n > 0) waits.AddRange(HearNew(next, n));
                        next = (next + n) % 91000;
                        Clock();
                        JObject woken = Letter();
                        wakes++;
                        did.Add("woken #" + Number(woken) + " with " + n + " heard");
                        if (!Woken(woken) || Wrong(woken, waits) is string) wrong = wrong ?? "a wake: " + (Woken(woken) ? Wrong(woken, waits) : Seen(woken));
                        else held[Number(woken)] = waits.ToList();
                    }
                    else if (what == 10) { saves.Add((Save(), waits.ToList())); did.Add("saved " + saves.Count); }
                    else if (what == 11 && saves.Count > 0)
                    {
                        int i = r.Next(saves.Count);
                        Load(saves[i].Note);
                        waits = saves[i].Waits.ToList();
                        held.Clear();
                        loads++;
                        did.Add("loaded " + (i + 1));
                    }
                    if (Since(waits) is string since) wrong = wrong ?? "what waits: " + since;
                }
                if (wrong != null) wrong = "game " + game + ", step " + did.Count + ": " + wrong + "; the last steps: " + string.Join(", ", did.Skip(Math.Max(0, did.Count - 12)));
            }
            _check(wrong == null, "lieutenant.news-answered: news, my words, answers to this message or that, wakes, saves and loads by chance: each message brings what no answer has told in that game, no more and no less ("
                   + (wrong ?? steps + " steps, " + answers + " answers, " + wakes + " wakes, " + loads + " loads") + ")");
        }
    }
}
