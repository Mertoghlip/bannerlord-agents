using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace BannerlordAgents
{
    /// <summary>
    /// What the game says of orders, for my lieutenant and for me (Dec 30; the entries lieutenant.news*, contract order-news): which news is grave, what says the same and becomes one line, how
    /// much a message shows and what it says of the rest. Until then a message brought the first six pieces of an hour, and once there were many the last twelve of all: on Spring 14 and
    /// Summer 6, 1091 the warnings for my camp at Nanduhirion were among those nobody read. It needs no game: the smoke test reads it.
    /// </summary>
    internal static class OrderNews
    {
        /// <summary>The settings lieutenant.news-names (1 to 40), lieutenant.news-lines (5 to 200) and lieutenant.news-my-lines (1 to 20).</summary>
        internal const int MostNames = 6, MostLines = 30, MyLines = 3;

        /// <summary>One piece of news as the game hears it. Party is the lord's, Place the castle or town of his order; both can be missing.</summary>
        internal sealed class Line
        {
            public double Hours;
            /// <summary>"tool": an order speaks while it runs; "order_ended".</summary>
            public string Kind;
            public string Text, Party, Place;
            /// <summary>The lord's name where the game's picture has it (null: read out of the text, where it can be).</summary>
            public string Lord;
            /// <summary>What it says, worked out once: a message brings the same news again until one is answered.</summary>
            internal Reading Read;
        }

        /// <summary>News that says the same of the same place or the same enemy: one line, the newest, with the lords it holds for.</summary>
        internal sealed class Group
        {
            public bool Grave;
            public double Hours;
            /// <summary>How many pieces of news it stands for.</summary>
            public int Count;
            public List<string> Lords;
            /// <summary>The line as it is told.</summary>
            public string Text;
            internal Topic About;
            /// <summary>The newest piece's own words, and what is added to them of the lords.</summary>
            internal string Newest, Tail;
        }

        /// <summary>What a piece of news is about. Those before Gathering are grave (lieutenant.news-grave), and for me the first of them come first.</summary>
        internal enum Topic { Relief, Beaten, Lost, Storm, Fight, Failed, Gathering, Siege, Guard, Shelter, Food, Hunt, Rest, Over, Held, Other }

        private static readonly string[] Words =
        {
            "sieges of ours with a relief coming or given up", "lords beaten or taken", "places of ours besieged or lost", "storms held back or waiting for a decision", "lords of ours in a fight", "orders that failed",
            "armies gathering", "sieges going on", "lords on guard or inside", "lords keeping out of danger", "food", "hunts, raids and watches", "rest, recruits and sales", "orders done", "lords held up on their way", "other matters"
        };

        /// <summary>A line read: what it is about, what it says of what (lines alike share it), and the lord's name in it.</summary>
        internal sealed class Reading
        {
            public Topic About;
            public string Key, Lord;
        }

        // ---------- the sentences ----------

        /// <summary>
        /// One sentence of the game's, as it is written in Tools\Library, Runner and Orders, up to where it stops telling what it is. {lord} is whom it is of; {at}, {foe}, {friend} and {what} tell
        /// one matter from another; ~ is whatever stands there (numbers, lists, other names); ^ ends a name before a number, a place or a bracket.
        /// </summary>
        private sealed class Sentence
        {
            public readonly Topic About;
            public readonly int Number;
            private readonly string _pattern, _mark;
            private Regex _rule;

            public Sentence(Topic about, string pattern, int number)
            {
                About = about;
                Number = number;
                _pattern = pattern;
                _mark = Regex.Split(pattern, @"\{\w+\}|[~^]").OrderByDescending(p => p.Length).First();   // looked for first, so that a line meets only the rules it may fit
            }

            public Match In(string text)
            {
                if (text.IndexOf(_mark, StringComparison.Ordinal) < 0) return Match.Empty;
                if (_rule == null)
                {
                    string rule = string.Concat(Regex.Split(_pattern, @"(\{\w+\}|[~^])").Select(p => p == "~" ? ".*?" : p == "^" ? @"(?= and \d| \d| at | \()" : p.StartsWith("{", StringComparison.Ordinal) ? "(?<" + p.Trim('{', '}') + ">.+?)" : Regex.Escape(p)));
                    _rule = new Regex("^" + rule, RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.Singleline);
                }
                return _rule.Match(text);
            }
        }

        private static readonly List<Sentence> Sentences = new List<Sentence>();

        private static void Sort(Topic about, params string[] patterns)
        {
            foreach (string p in patterns) Sentences.Add(new Sentence(about, p, Sentences.Count));
        }

        static OrderNews()
        {
            // a relief for a place we besiege, and a siege that ends undone
            Sort(Topic.Relief,
                "A relief is coming to {at}:",
                "A relief of strength ~ is already coming to {at}, against ~, while {lord} is still on his way there",
                "{lord} holds off besieging {at}: the relief",
                "{lord} storms {at} as soon as the camp may, by your bar: the relief",
                "{lord} lifts the siege of {at} by your bar: the relief",
                "{lord} lifted the siege of {at}, but no castle or town of yours is free",
                "The siege of {at} is given up: ~ is needed to help {friend}, fighting {foe}^",
                "The siege of {at} is given up for the fight against {foe}, which {lord} cannot reach in time",
                "The siege of {at} was broken.");
            // a storm that is held back or waits for a decision
            Sort(Topic.Storm,
                "{lord} holds the storm of {at} (the storm guard)",
                "Decide on the storm of {at}:~ long enough for every lord of other realms",
                "Decide on the storm of {at}:");
            // a lord or an army of ours attacked; so is a fight at our camp told, by those who ride to it
            Sort(Topic.Fight,
                "{lord} rides with all haste to relieve {friend}, fighting {foe}^",
                "{lord} turns back from helping {friend} against {foe}:");
            // one who was beaten, taken or whose army is gone
            Sort(Topic.Beaten,
                "{friend}, whom {lord} followed, is gone (",
                "{friend}, whom {lord} backed as a reserve, is gone (",
                "{friend}'s party is gone, so {lord} could not join its army",
                "{lord}'s army broke up before it formed");
            // a place of ours besieged, or lost
            Sort(Topic.Lost,
                "{at}, where {lord} was gathering his army, is besieged",
                "{at}, where {lord} was gathering his army, is lost",
                "{at} is besieged by strength ~. {lord} goes at the camp:",
                "{at} is besieged by strength ~, with {lord} inside",
                "{at} is besieged by strength ~, and its besiegers are out of your sight, so {lord} can't weigh",
                "{at} is besieged by strength ~, but {lord} doesn't go at it: he has only",
                "{at} is besieged by strength ~, but {lord} doesn't go at it yet",
                "{at} is besieged by strength ~, too strong for {lord} to break",
                "{at} is besieged by ~); {lord} is inside with strength ~. Even with him inside, it would not hold",
                "{at} is besieged by ~); {lord} is inside with strength",
                "{at}, besieged by ~, would not hold any more, even with {lord} inside",
                "{at} is besieged ~ while {lord} is outside it, so",
                "{at} is now under siege. {lord} is strong enough",
                "{at} is now under siege, and {lord} is still too weak",
                "{lord} is strong enough and sets out now to attack the siege camp at {at}.",
                "{lord} is now strong enough and sets out to attack the siege camp at {at}.",
                "{lord} is still too weak to attack the siege camp at {at}.",
                "{lord} waited ~ hours for enough strength to relieve {at}, is still too weak, and gives up",
                "{lord} comes out of {at} at the camp of {foe} that besieges it",
                "{lord} holds back from {foe}'s camp: it is storming {at} now",
                "{at}, where {lord} meant to shelter, is besieged or lost");
            Sort(Topic.Over, "{at} has fallen to your realm, so {lord}'s harassing of it is over");
            Sort(Topic.Lost,
                "{at} has fallen, so {lord}'s guard of it is over",
                "{at} has fallen: it is no longer ours. {lord}'s",
                "{at} has fallen: it is no longer ours. {lord} was still waiting",
                "{at} is lost: it is no longer yours or an ally's, so {lord} does not garrison it",
                "{at} is lost: it is no longer yours or an ally's, so {lord}'s garrison there is over",
                "{at} is no longer friendly, so {lord} rests there no longer",
                "{at} is no longer friendly, so {lord} does not go there",
                "{at} is no longer friendly, so {lord} does not cash in there",
                "{at} is no longer friendly, so {lord} did not rest there");
            // an order that failed: the library ends these with "fail"
            Sort(Topic.Failed,
                "{foe} (strength ~) marches on {at}, which would not hold against that, even with {lord} inside, so he does not garrison it",
                "{foe} (strength ~) marches on {at}, which would not hold against that, even with {lord} inside: he leaves it",
                "{foe} marches on {at}, which would not hold against his strength of ~: {lord} gives up his guard of it",
                "Strength ~, besides {foe} and those who could join its fight, could reach {lord} near {at} within ~ he gives up the harassing",
                "Strength ~ could reach {lord} near {at} within ~ he gives up the harassing",
                "Enemy strength ~ could reach {at} within ~ of the strength of {lord}'s harassing group ~ he gives up the harassing",
                "{lord} has not been able to come back out of ~ He gives up harassing {at}.",
                "{lord} broke off the attack on {foe}:",
                "{lord} gave up the chase of {foe}:",
                "{lord} stopped hunting {foe}:",
                "{lord} gave up the raid on {at} on his way there:",
                "{lord}'s next order was refused: {what}.",
                "{lord}'s ~ order could not be carried on from the save: {what}.",
                "{lord}'s ~ order could not be carried out",
                "{lord}'s ~ order was broken off");

            // from here on nothing is grave: a lord goes on as ordered, waits, rests, has long stayed inside or is done
            Sort(Topic.Gathering,
                "{lord} waited ~ hours near {at};~ Besieging now.",
                "{lord} waited ~ hours at {at} and nobody has come",
                "{lord} waited ~ hours at {at}, and his army",
                "{lord}'s army has formed at {at} with every lord",
                "{lord} gathers an army at {at}, but his order does not say");
            Sort(Topic.Siege,
                "{lord}'s storm of {at} is clear:",
                "{lord} set out for the walls of {at} ~ and no siege camp of yours stands there yet",
                "{lord} joins your siege camp at {at} for the storm",
                "After ~ of the camp's fire ~ of the human player's engines in {at} still work",
                "{foe} leads your siege camp at {at} and has no siege order",
                "The fight for which the siege of {at} was given up is over for",
                "{lord} is inside {at}, out of the relief's way");
            Sort(Topic.Guard,
                "{lord} has stayed inside {at} for ",
                "{lord} has sheltered inside {at} for ",
                "{lord} stays at {at}, although it would not hold against",
                "{foe} (strength ~) marches on {at}, which would not hold against that, even with {lord} inside. {lord2} still rides in",
                "{foe} (strength ~) marches on {at}, which would not hold against that, even with {lord} inside. He stays",
                "The siege of {at} is over; {lord} is still inside",
                "{at} is not under siege, so {lord} has nothing to relieve yet",
                "{lord} could not go on guard after all ({what})",
                "{lord} cannot go on guard and holds where he is");
            Sort(Topic.Shelter,
                "{lord} is sheltering in {at} from {foe}^",
                "{lord} changes his shelter from ~, which would not hold against {foe} marching on it, to {at}.",
                "{lord} is falling back, away from {foe}^");
            Sort(Topic.Food,
                "{lord} has food for 0 days and lost",
                "{lord}'s food runs low in the siege camp at {at}:",
                "{lord}'s food runs low in {at}:");
            Sort(Topic.Hunt,
                "{foe} is gone (~), so {lord}'s attack is over",
                "{foe} is gone (~), so {lord}'s hunt is over",
                "{foe} is gone (~), so {lord} stopped shadowing it",
                "{foe} marches as fast as {lord} or faster",
                "{lord} lost track of {foe} and stopped shadowing it",
                "{lord} lost track of {foe}:",
                "{lord} lost sight of {foe}, last seen",
                "{lord} has {foe} in sight again",
                "{lord} is shadowing {foe} (strength",
                "{lord}, shadowing {foe}: it has changed course",
                "{lord}, shadowing {foe} (strength",
                "{lord} has taken up the watch at {at}.",
                "{lord}, who harasses {at}, is down to",
                "{lord} has nothing left to raid around {at}.",
                "Your lords sent at {foe} close in and wait",
                "{lord} and the ~ other lords of yours in position strike {foe} together",
                "{lord} strike {foe} together");
            Sort(Topic.Rest,
                "{lord} has rested at {at}:",
                "{lord} rested ~ days at {at}:",
                "{lord} can march at full pace again at {at}:",
                "{lord} has recruited for ~, the longest his order allows",
                "{lord} cashed in:");
            Sort(Topic.Over,
                "{at} is taken.",
                "{at} is no longer an enemy's, so {lord}'s siege of it is over",
                "{at} is no longer an enemy's, so {lord}'s harassing of it is over",
                "The siege of {at} is over and the place is still ours. {lord}'s attack",
                "The siege of {at} is over and the place is still ours. {lord} was still waiting",
                "No siege of {at} has begun in the ~ hours {lord} waited for one",
                "{lord} reached {at}.",
                "{lord} reached {at} as ordered",
                "{lord}'s ~ order is over.",
                "{lord}'s next order, {what}, is carried out",
                "{lord}'s next order does not start: {what}.",
                "{lord} does not go on guard after all: {what}.",
                "{lord} no longer marches in {friend}'s army",
                "~ lords no longer march in {friend}'s army",
                "~ no order of the ruler's own left in Party AI Controls");
            Sort(Topic.Held,
                "{lord} has not moved for ~ hours, ~ from {at};",
                "{lord} is held in a raid of {at} that the game began");
        }

        private static Regex Rule(string pattern) => new Regex(pattern, RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.Singleline);

        // an order's own end: "The order "Imák besiege Nanduhirion (muster_hours 36), then rest" ended: the lord was taken prisoner." (Orders.Note), and the same as its runner tells it (Runner.Ending)
        private static readonly Regex Ended = Rule("^The order \"(?<order>.+?)\" ended: (?<why>.+)$");
        private static readonly Regex Over = Rule(@"^(?<lord>.+?)'s (?<tool>[a-z_0-9]+) order is over: (?<why>.+?)\.(?: |$)");
        /// <summary>An order in words without its settings, the lords beside him and what comes after it (Orders.DescribeTool): whom it is of, and what he does where.</summary>
        private static readonly Regex OrderWords = Rule(@"^(?<lord>.+?) (?<what>(?:goes to|goes inside|goes close|marches to|patrols around|attacks|follows|leaves the holding|recruits from|fills the ranks|holds position|gathers an army|keeps watch|"
                                                        + @"shadows|defends|besieges|raids|besiege|defend|garrison|harass|raid|relieve|rest|sell|screen|supply|hunt|reserve|disband)\b.*?)(?: \([a-z_]+ .*|, with .*|, then .*)?$");
        // its reasons that are no "done" (lieutenant.news-grave): he is beaten or taken, the place is lost or shut in, or it could not be carried out
        private static readonly Regex WhyBeaten = Rule(@"taken prisoner|\bdied\b|\bbeaten\b|party is gone"), WhyLost = Rule(@" fell to | is no longer yours or an ally's| is under siege"),
                                      WhyFailed = Rule(@"\bcould not\b|\bcannot\b|the lord is no longer in |no food to spare|is no castle or town|\brefused\b|\bfailed\b");

        // what an order says of a watch: the parties it names, without their numbers and what they do
        private static readonly Regex Sees = Rule(@"^(?<lord>.+?)(?:, keeping watch at (?<at>.+?)(?:, sees |: )|'s screen near (?<at>.+?) sees )(?<seen>.+)$");

        /// <summary>A sentence not among those above (an order my lieutenant wrote itself, one still to be written): grave by the words it uses.</summary>
        private static readonly KeyValuePair<Topic, Regex>[] ByWords =
        {
            new KeyValuePair<Topic, Regex>(Topic.Beaten, Rule(@"\btaken prisoner\b|\b(?:is|are|was|were|been) (?:beaten|defeated|routed|captured|destroyed)\b")),
            new KeyValuePair<Topic, Regex>(Topic.Relief, Rule(@"\brelief\b.*\b(?:is coming|are coming|comes for|could reach)\b")),
            new KeyValuePair<Topic, Regex>(Topic.Storm, Rule(@"\bholds? (?:back )?(?:the|its|his|their) storm\b|\bDecide on the storm\b|\bstorm\b.*\buntil you decide\b")),
            new KeyValuePair<Topic, Regex>(Topic.Lost, Rule(@"\b(?:is|are|was|were|been|now) (?:besieged|under siege|being stormed)\b|\bhas fallen\b|\bfell to\b|\bis lost\b")),
            new KeyValuePair<Topic, Regex>(Topic.Fight, Rule(@"\b(?:is|are|was|were|been|being) (?:attacked|under attack)\b")),
            new KeyValuePair<Topic, Regex>(Topic.Failed, Rule(@"\bfailed\b|\bcould not be carried out\b|\bgives? up\b|\bgave up\b|\bwas refused\b|\bbroke off\b|\bbroken off\b"))
        };
        // said beside what an order ended with: the next one, which counted on it, doesn't start; and he is shut in
        private static readonly Regex NextLost = Rule(@"\b(?:[Ii]ts|the) next order does not start"), ShutIn = Rule(" stays inside .+? while it is besieged");

        private static readonly Regex Numbers = Rule(@"\d[\d.,]*|\ban hour\b"), Many = Rule(@"\b(hour|day|time|lord)s\b"), AfterName = Rule(@"[,;].*$");
        private static string Bare(string text) => Many.Replace(Numbers.Replace(text, "#"), "$1").Replace("an hour", "# hour");

        /// <summary>The name a sentence begins with: words with a capital, and the small ones within it ("Galadriel, Lady of Lothlórien").</summary>
        private static readonly Regex FirstName = Rule(@"^(?!(?:The|A|An|No|After|Your|Enemy|Strength|At|In|All|One|It|Its|His|He)\b)\p{Lu}[\p{L}\p{M}\p{Nd}'’\-]*?(?:,? (?:(?:of|the|son|daughter|de|al|el|ibn|bin) )*\p{Lu}[\p{L}\p{M}\p{Nd}'’\-]*?)*(?='s |’s |,? \p{Ll})");

        /// <summary>What a line says, of what, and whom it names. Worked out once.</summary>
        internal static Reading ReadingOf(Line l)
        {
            if (l.Read != null) return l.Read;
            Reading r = ReadOut(l, (l.Text ?? "").Trim());
            // not lost beside an order that was done: what it was to lead to doesn't come
            if (r.About >= Topic.Gathering) r.About = NextLost.IsMatch(l.Text ?? "") ? Topic.Failed : ShutIn.IsMatch(l.Text ?? "") ? Topic.Lost : r.About;
            return l.Read = r;
        }

        private static Reading ReadOut(Line l, string text)
        {
            string Named(Match m, string group) => m.Groups[group].Success ? m.Groups[group].Value.Trim() : null;
            Match end = Ended.Match(text);
            if (end.Success)
            {
                Match order = OrderWords.Match(end.Groups["order"].Value);
                string lord = l.Lord ?? Named(order, "lord"), what = order.Success ? Named(order, "what") : Without(end.Groups["order"].Value, l.Lord);
                return new Reading { About = Why(end.Groups["why"].Value), Lord = lord, Key = "ended|" + Bare(what) + "|" + Bare(end.Groups["why"].Value) };
            }
            Match over = Over.Match(text);
            if (over.Success)
                return new Reading { About = Why(over.Groups["why"].Value), Lord = Named(over, "lord"), Key = "over|" + over.Groups["tool"].Value + "|" + l.Place + "|" + Bare(over.Groups["why"].Value) };
            foreach (Sentence s in Sentences)
            {
                Match m = s.In(text);
                if (!m.Success) continue;
                string[] of = { Named(m, "at"), Named(m, "foe"), Named(m, "friend"), m.Groups["what"].Success ? Bare(Named(m, "what")) : null };
                // no place and no enemy named: the place of his order tells one from another
                return new Reading { About = s.About, Lord = Named(m, "lord"), Key = s.Number + "|" + (of.All(x => x == null) ? "@" + l.Place : string.Join("|", of)) };
            }
            Match sees = Sees.Match(text);
            if (sees.Success)
                return new Reading
                {
                    About = Topic.Hunt, Lord = Named(sees, "lord"),
                    Key = "sees|" + Named(sees, "at") + "|" + string.Join("|", Regex.Split(sees.Groups["seen"].Value, @"\. Also ").Select(p => AfterName.Replace(p, "")).OrderBy(p => p, StringComparer.Ordinal))
                };
            // a sentence nobody has sorted: alike when nothing but numbers and the lord's own name differs
            string first = l.Lord ?? (l.Party != null && FirstName.Match(text) is Match f && f.Success ? f.Value : null);
            Topic about = ByItsWords(text) ?? (l.Kind == "order_ended" ? Topic.Over : Topic.Other);
            return new Reading { About = about, Lord = first, Key = "said|" + l.Place + "|" + Bare(Without(text, first)) };
        }

        private static string Without(string text, string name) => string.IsNullOrEmpty(name) ? text : text.Replace(name, "");

        private static Topic? ByItsWords(string text) => ByWords.Where(w => w.Value.IsMatch(text)).Select(w => (Topic?)w.Key).FirstOrDefault();

        private static Topic Why(string why) => WhyBeaten.IsMatch(why) ? Topic.Beaten : WhyLost.IsMatch(why) ? Topic.Lost : WhyFailed.IsMatch(why) ? Topic.Failed : ByItsWords(why) ?? Topic.Over;

        /// <summary>Is a sentence among those sorted here (the smoke test asks for every one of the library's)?</summary>
        internal static bool Knows(string text) => !ReadOut(new Line { Text = text }, text).Key.StartsWith("said|", StringComparison.Ordinal);

        // ---------- drawn together ----------

        /// <summary>Is it grave (lieutenant.news-grave)?</summary>
        public static bool Grave(Line l) => ReadingOf(l).About < Topic.Gathering;

        /// <summary>News alike as one line each, the grave ones first, then the newest (lieutenant.news-together).</summary>
        public static List<Group> Together(IEnumerable<Line> lines) => Ordered(Drawn(lines));

        private static List<Group> Ordered(IEnumerable<Group> groups) => groups.OrderByDescending(g => g.Grave).ThenByDescending(g => g.Hours).ToList();

        private static List<Group> Drawn(IEnumerable<Line> lines)
        {
            // the newest first; of one hour the one that came last
            List<Line> all = lines.Where(l => l != null && !string.IsNullOrWhiteSpace(l.Text)).Reverse().OrderByDescending(l => l.Hours).ToList();
            // a lord whom one line doesn't name is often named by another of his
            var names = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (Line l in all) if (l.Party != null && (l.Lord ?? ReadingOf(l).Lord) is string known && (l.Lord != null || !names.ContainsKey(l.Party))) names[l.Party] = known;
            var groups = new Dictionary<string, List<Line>>(StringComparer.Ordinal);
            var order = new List<List<Line>>();
            foreach (Line l in all)
            {
                string key = ReadingOf(l).About + "|" + ReadingOf(l).Key;
                if (!groups.TryGetValue(key, out List<Line> same)) order.Add(groups[key] = same = new List<Line>());
                same.Add(l);
            }
            return order.Select(same => AsOne(same, names)).ToList();
        }

        private static Group AsOne(List<Line> same, Dictionary<string, string> names)
        {
            Line newest = same[0];
            var lords = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (Line l in same)
            {
                string name = l.Party != null && names.TryGetValue(l.Party, out string n) ? n : l.Lord ?? ReadingOf(l).Lord;
                if ((l.Party ?? name) is string who && seen.Add(who)) lords.Add(name ?? IdOf(l.Party));
            }
            string text = newest.Text.Trim(), named = string.Join(", ", lords.Take(MostNames)) + (lords.Count > MostNames ? " and " + (lords.Count - MostNames) + " others" : "");
            string tail = lords.Count > 1 ? " (the same" + (same.Count > lords.Count ? " " + same.Count + " times," : "") + " for " + lords.Count + " lords: " + named + ")"
                        : same.Count > 1 ? " (the same " + same.Count + " times" + (lords.Count == 1 && !text.Contains(lords[0]) ? ", for " + lords[0] : "") + ")"
                        : lords.Count == 1 && !text.Contains(lords[0]) ? " (for " + lords[0] + ")" : "";
            Topic about = ReadingOf(newest).About;
            return new Group { Grave = about < Topic.Gathering, Hours = newest.Hours, Count = same.Count, Lords = lords, About = about, Newest = text, Tail = tail, Text = Text.When(newest.Hours) + " · " + text + tail };
        }

        /// <summary>A lord whom nothing names goes by his id: his party's, without the game's ending.</summary>
        private static string IdOf(string party)
        {
            int end = party.IndexOf("_party", StringComparison.Ordinal);
            return end > 0 ? party.Substring(0, end) : party;
        }

        // ---------- as it is told ----------

        /// <summary>
        /// The lines of a message (lieutenant.news-none-lost, news-beyond): every grave one, the newest of the rest, and in the last line how many more there are, of which kinds, and where they stand.
        /// </summary>
        public static List<string> ForLieutenant(IEnumerable<Line> lines) => Told(Together(lines), g => "", "");

        /// <summary>The news of lords whom watches follow (key: the watch's name), told in the same way (lieutenant.news-watched).</summary>
        public static List<string> Watched(IEnumerable<KeyValuePair<string, Line>> lines)
        {
            var of = new Dictionary<Group, string>();
            foreach (IGrouping<string, KeyValuePair<string, Line>> watch in lines.GroupBy(kv => kv.Key ?? ""))
                foreach (Group g in Together(watch.Select(kv => kv.Value))) of[g] = "Your watch \"" + watch.Key + "\": ";
            return Told(Ordered(of.Keys), g => of[g], "Your watches: ");
        }

        private static List<string> Told(List<Group> groups, Func<Group, string> head, string restHead)
        {
            List<Group> rest = groups.Where(g => !g.Grave).ToList(), left = rest.Skip(MostLines).ToList();
            var told = groups.Where(g => g.Grave).Select(g => head(g) + "GRAVE, " + g.Text).Concat(rest.Take(MostLines).Select(g => head(g) + g.Text)).ToList();
            if (left.Count > 0)
            {
                int pieces = left.Sum(g => g.Count);
                told.Add(restHead + left.Count + " more line" + (left.Count == 1 ? "" : "s") + (pieces > left.Count ? " (" + pieces + " pieces of news)" : "") + (left.Count == 1 ? " is" : " are") + " not shown, older than these and none of them grave: "
                         + Kinds(left, g => g.Count) + ". All of it stands word for word in conversation.txt.");
            }
            return told;
        }

        private static string Kinds(IEnumerable<Group> groups, Func<Group, int> many)
            => string.Join(", ", groups.GroupBy(g => g.About).OrderBy(k => k.Key).Select(k => k.Sum(many) + " on " + Words[(int)k.Key]));

        /// <summary>The longest a line of the game's is for me, and what a shorter one may still be filled up to, in letters. My lieutenant has them whole.</summary>
        private const int MyLongest = 300, MyShortest = 120;

        /// <summary>
        /// What I am shown of one hour's news (lieutenant.news-for-me): the grave kind alone, drawn together, at most MyLines lines, the last of which says how many more there are. What
        /// endangers an army or a siege comes before single lords' fights and failed orders; of the fights the one most lords ride to is first, of all else the newest.
        /// </summary>
        public static List<string> ForMe(IEnumerable<Line> lines)
        {
            List<Group> grave = Drawn(lines).Where(g => g.Grave).OrderBy(g => g.About).ThenByDescending(g => g.About == Topic.Fight ? g.Lords.Count : 0).ThenByDescending(g => g.Hours).ToList();
            int whole = grave.Count <= MyLines ? grave.Count : MyLines - 1;
            List<string> told = grave.Take(whole).Select(g => Text.When(g.Hours) + " · " + Shortened(g.Newest) + g.Tail).ToList();
            if (grave.Count > whole) told.Add("And " + (grave.Count - whole) + " more of this hour: " + Kinds(grave.Skip(whole), g => 1) + ".");
            return told;
        }

        /// <summary>Its first sentences: some go on for a thousand letters with what an agent may do about it.</summary>
        private static string Shortened(string text)
        {
            if (text.Length <= MyLongest) return text;
            int end = -1;
            for (int at = text.IndexOf(". ", StringComparison.Ordinal); at >= 0 && at < MyLongest && end < MyShortest; at = text.IndexOf(". ", at + 1, StringComparison.Ordinal)) end = at;
            return (end > 0 ? text.Substring(0, end + 1) : text.Substring(0, text.LastIndexOf(' ', MyLongest)).TrimEnd(',', ';', ':')) + " ...";
        }
    }
}
