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
        internal static int MostNames = 6, MostLines = 30, MyLines = 3;

        /// <summary>One piece of news as the game hears it. Party is the lord's, Place the castle or town of his order; both can be missing.</summary>
        internal sealed class Line
        {
            public double Hours;
            /// <summary>"tool": an order speaks while it runs; "order_ended"; "order_arrived".</summary>
            public string Kind;
            public string Text, Party, Place;
            /// <summary>The lord's name where the game's picture has it (null: read out of the text, where it can be).</summary>
            public string Lord;
            /// <summary>What kind of message it is, where the order that sent it says so (contract safer-orders, Trigger.News; null: it goes by its text).</summary>
            public string News;
            /// <summary>The lords and holdings of my realm that its text names, for a sentence nobody has sorted (null: not known).</summary>
            public List<string> Ours;
            /// <summary>The watch that follows its lord: it is that watch's news then, and no other (lieutenant.news-watched).</summary>
            public string Watch;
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
            /// <summary>The hour of its oldest piece.</summary>
            internal double Since;
            /// <summary>The newest piece's own words, and what is added to them of the lords.</summary>
            internal string Newest, Tail;
        }

        /// <summary>What a piece of news is about: first the grave ones, the gravest first (lieutenant.news-grave), up to Failed.</summary>
        internal enum Topic { Relief, Storm, Lost, Lords, Failed, Gathering, Siege, Guard, Shelter, Food, Hunt, Rest, Over, Held, Other }

        private static readonly string[] Words =
        {
            "sieges of ours with a relief coming, a fight at the camp, or given up", "storms held back or waiting for a decision", "places of ours besieged or lost", "lords or armies of ours attacked, beaten or taken", "orders that failed",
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
        /// One sentence of the game's, as it is written in Tools\Library, Runner and Orders, up to where it stops telling what it is. {lord} is whom it is of; {at}, {foe}, {friend}, {tool} and {what} tell
        /// one matter from another; ~ is whatever stands there (numbers, lists, other names); ^ ends a name before a number, a place or a bracket;
        /// {spot} is a fight's place, "15 south-east of Erebor (" or "at Erebor (", and gives {at}.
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
                    string rule = string.Concat(Regex.Split(_pattern, @"(\{\w+\}|[~^])").Select(p => p == "~" ? ".*?" : p == "^" ? @"(?= and \d| \d| at | \()" : p == "{spot}" ? @"(?: \d[\d.,]* [a-z\-]+ of| at) (?<at>[^(]+?) \(" : p.StartsWith("{", StringComparison.Ordinal) ? "(?<" + p.Trim('{', '}') + ">.+?)" : Regex.Escape(p)));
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
                "Your siege camp at {at} is attacked:",
                "A relief is coming to {at}:",
                "A relief of strength ~ is already coming to {at}, against ~, while {lord} is still on his way there",
                "{lord} holds off besieging {at}: the relief",
                "{lord} storms {at} as soon as the camp may, by your bar: the relief",
                "{lord} lifts the siege of {at} by your bar: the relief",
                "{lord} pulls back from the siege of {at} by your limit:",
                "The limit at which {lord} would pull back from the siege of {at} is reached:",
                "{lord} gives up gathering his army at {at} by his limit for pulling back:",
                "{lord}'s army no longer stands ready at {at}, by its limit for pulling back:",
                "{lord} lifted the siege of {at}, but no castle or town of yours is free",
                "The siege of {at} is given up: ~ is needed to help ~, fighting {foe}^",
                "The siege of {at} is given up for the fight against {foe}, which {lord} cannot reach in time",
                "The siege of {at} was broken.");
            // a storm that is held back or waits for a decision
            Sort(Topic.Storm,
                "{lord} holds the storm of {at} (the storm guard)",
                "Decide on the storm of {at}:~ long enough for every lord of other realms",
                "Decide on the storm of {at}:",
                "The storm of {at} has not begun, ~ hours after",
                // a relief of ours that waits before a besieged place and asks what to do
                "~ to break the siege of {at}. Our side: ~ All whose orders are to break this siege, however late they come, fall short of that",
                "~ to break the siege of {at}. Our side: ~ The relief has waited ~ What should they do?",
                "~ All whose orders are to break this siege, however late they come, fall short of that",
                "~ The relief has waited ~ hours. What should they do?");
            // a lord or an army of ours attacked, as those tell it who ride there or turn back, beaten, taken or gone. A fight is one by its enemy and the place where it is fought, whomever of ours
            // they name in it: many bands go by the same name ("Gundabad Orc Raiders"). Those who turn back name no place, so there the lord they leave tells one fight from another
            Sort(Topic.Lords,
                "{lord} rides with all haste to relieve ~, fighting {foe}{spot}",
                "{lord} rides with all haste to relieve {friend}, fighting {foe}^",
                "{lord} turns back from helping {friend} against {foe}:",
                "{lord} leaves the siege of {at} for want of food.",
                "~ of the lords whom {lord}'s {tool} order waits for at {at} can't come any more:",
                "~ of the lords whom {lord}'s {tool} order waits for can't come any more:",
                "{friend}, whom {lord} followed, is gone (",
                "{friend}, whom {lord} backed as a reserve, is gone (",
                "{friend}'s party is gone, so {lord} could not join its army",
                "{lord}'s army broke up before it formed");
            // a place of ours besieged, or lost
            Sort(Topic.Lost,
                "{at}, where {lord} was gathering his army, is besieged by {foe} (",
                "{at}, where {lord} was gathering his army, is besieged",
                "{at}, where {lord} was gathering his army, is lost",
                "{at}, where {lord}'s army stood ready, is lost",
                "{at}, where {lord}'s army stood ready, is besieged",
                "{lord} does not set out for {at} by his limit for pulling back",
                "{at} is besieged by strength ~. {lord} goes at the camp:",
                "{at} is besieged by strength ~, with {lord} inside",
                "{at} is besieged by strength ~, and its besiegers are out of your sight, so {lord} can't weigh",
                "{at} is besieged by strength ~, but {lord} doesn't go at it: he has only",
                "{at} is besieged by strength ~, but {lord} doesn't go at it yet",
                "{at} is besieged by strength ~, too strong for {lord} to break",
                "{at} is besieged by {foe} (strength ~); {lord} is inside with strength ~. Even with him inside, it would not hold",
                "{at} is besieged by {foe} (strength ~); {lord} is inside with strength",
                "{at}, besieged by {foe} (strength ~), would not hold any more, even with {lord} inside",
                "{at} is besieged by {foe} (strength ~) while {lord} is outside it, so his garrison",
                "{at} is besieged by {foe} (strength ~) while {lord} is outside it, so he cannot garrison",
                "{at} is besieged (your realm does not see by whom) while {lord} is outside it, so his garrison",
                "{at} is besieged (your realm does not see by whom) while {lord} is outside it, so he cannot garrison",
                "{at} is now under siege. {lord} is strong enough",
                "{lord} is strong enough to attack the siege camp at {at}, but stays in place by his limit",
                "{lord} is strong enough to attack the siege camp at {at} now, but does not set out by his limit",
                "{at} is now under siege, and {lord} is still too weak",
                "{lord} is strong enough and sets out now to attack the siege camp at {at}.",
                "{lord} is now strong enough and sets out to attack the siege camp at {at}.",
                "{lord} is still too weak to attack the siege camp at {at}.",
                "{lord} waited ~ hours for enough strength to relieve {at}, is still too weak, and gives up",
                "{lord} waited ~ hours to relieve {at}, is held by his limit for pulling back to the end, and gives up",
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
            // an order that failed, or ended undone: the library ends these with "fail" or "stop"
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
                "{lord}'s {tool} order could not be carried on from the save: {what}.",
                "{lord}'s {tool} order could not be carried out",
                "{lord}'s {tool} order was broken off",
                "{lord} is inside {at}, out of the relief's way",
                "The fight for which the siege of {at} was given up is over for");

            // from here on nothing is grave: a lord goes on as ordered, waits, rests, has long stayed inside or is done
            Sort(Topic.Gathering,
                "{lord} waited ~ hours near {at};~ Besieging now.",
                "{lord} waited ~ hours at {at} and nobody has come~ He has no next order",
                "{lord} waited ~ hours at {at} and nobody has come",
                "{lord} waited ~ hours at {at}, and his army~ It has no next order",
                "{lord} waited ~ hours at {at}, and his army",
                "{lord}'s army has formed at {at} with every lord~ It has no next order",
                "{lord}'s army has formed at {at} with every lord",
                "{lord} gathers an army at {at}, but his order does not say",
                "{lord}'s army has stood ready at {at} for ~ hours without another order");
            Sort(Topic.Siege,
                "The storm of {at} has begun:",
                "{lord}'s storm of {at} is clear:",
                "{lord} set out for the walls of {at} ~ and no siege camp of yours stands there yet",
                "{lord} joins your siege camp at {at} for the storm",
                "After ~ of the camp's fire ~ of the human player's engines in {at} still work",
                "{foe} leads your siege camp at {at} and has no siege order");
            Sort(Topic.Guard,
                "{lord} has stayed inside {at} for ",
                "{lord} is inside {at}, home from the siege of ",
                "{lord} has sheltered inside {at} for ",
                "{lord} stays at {at}, although it would not hold against {foe} marching on it",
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
                "{lord}'s {tool} order is over.",
                "{lord}'s next order, {what}, is carried out",
                "{lord}'s next order does not start: {what}.",
                "{lord} does not go on guard after all: {what}.",
                "{lord} no longer marches in {friend}'s army",
                "~ lords no longer march in {friend}'s army",
                "~ no order of the ruler's own left in Party AI Controls");
            Sort(Topic.Held,
                "{lord} has not set out on his {tool} order",
                "Nobody whom {lord} waits for at {at} is there or on his way",
                "Nobody whom {lord} waits for is there or on his way",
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
        // its reasons that are no "done" (lieutenant.news-grave): he is beaten or taken, the place is lost or shut in, or it ended undone
        private static readonly Regex WhyBeaten = Rule(@"taken prisoner|\bdied\b|\bbeaten\b|party is gone"), WhyLost = Rule(@" fell to | is no longer yours or an ally's| is under siege"),
                                      WhyFailed = Rule(@"\bcould not\b|\bcannot\b|the lord is no longer in |joined another lord's army|can no longer give recruits|no food to spare|is no castle or town|\brefused\b|\bfailed\b"),
                                      // a recruiting round (Round)
                                      Recruits = Rule(@"\b(?:recruits?|fills the ranks)\b"),
                                      // the only reasons that say it was done, or that I or my lieutenant wanted something else: any other left it undone
                                      WhyDone = Rule(@"^(?:arrived\b|volunteers are within reach\b|nothing left to recruit\b)|^(?:called to|joined|handed over|released by|replaced by|the ranks are full|three days at|the target is)[ ,]|\bneeds no food\b| was taken\b| has been looted\b| is no longer an enemy|\bled by the game\b|\bis done\b");

        // what an order says of a watch: the parties it names, without their numbers and what they do
        private static readonly Regex Sees = Rule(@"^(?<lord>.+?)(?:, keeping watch at (?<at>.+?)(?:, sees |: )|'s screen near (?<at>.+?) sees )(?<seen>.+)$");

        /// <summary>The kinds of message that say themselves what they are (Line.News, contract safer-orders). An order that hasn't begun yet and an army that went home after standing ready aren't grave.</summary>
        private static readonly Dictionary<string, Topic> Kinded = new Dictionary<string, Topic>(StringComparer.Ordinal)
        {
            ["camp_attacked"] = Topic.Relief, ["pulled_back"] = Topic.Relief, ["gather_broken_off"] = Topic.Relief, ["relief_asks"] = Topic.Storm, ["storm_not_begun"] = Topic.Storm,
            ["lord_lost"] = Topic.Lords, ["hungry_home"] = Topic.Lords, ["not_begun"] = Topic.Held, ["storm_begun"] = Topic.Siege, ["went_home"] = Topic.Guard
        };

        // whom a sign must happen to: anyone; anyone but surely the enemy; surely the enemy
        private const int Anyone = 0, NotTheirs = 1, Theirs = 2;

        /// <summary>
        /// A sentence not among those above (an order my lieutenant wrote itself, one still to be written): grave by the words it uses, the gravest first. What is denied isn't news of it ("No relief
        /// could reach ..."), nor what befalls an enemy ("Bolga was beaten").
        /// </summary>
        private static readonly (Topic About, int Whom, Regex Words)[] Signs =
        {
            (Topic.Relief, Anyone, Rule(@"\b(?:attacks?|attacked|strikes?|storms?) (?:our|your) (?:siege )?camp\b|\b(?:[Oo]ur|[Yy]our) (?:siege )?camp\b[^.,;:]*? (?:is|was) (?:being )?(?:attacked|under attack)\b|\b(?:fight|battle)s? at (?:our|your) (?:siege )?camp\b")),
            (Topic.Relief, Anyone, Rule(@"\b[Rr]elief\b[^.;:]*?\b(?:is coming|are coming|is on its way|comes|marches|could reach)\b|\b[Ee]nem(?:y|ies)\b[^.;:]*? to relieve\b")),
            (Topic.Relief, Theirs, Rule(@"\b(?:marche?s?|rides?|comes?|moves?|heads?)\b[^.,;:]*? to relieve\b")),
            (Topic.Storm, Anyone, Rule(@"\bholds? (?:back )?(?:the|its|his|their) storm\b|\bDecide on the storm\b|\bstorm\b[^.;:]*\buntil you decide\b")),
            (Topic.Lost, NotTheirs, Rule(@"\b(?:is|are|was|were|been|now) (?:besieged|under siege|being stormed)\b")),
            (Topic.Lost, Anyone, Rule(@"\bhas fallen\b|\bfell to\b|\bis lost\b")),
            (Topic.Lost, NotTheirs, Rule(@"\b(?:besieges?|lays? siege to) (?<where>[^.;:]+)")),
            (Topic.Lords, NotTheirs, Rule(@"\btaken prisoner\b|\b(?:is|are|was|were|been|being) (?:beaten|defeated|routed|captured|destroyed|attacked|under attack)\b")),
            (Topic.Failed, NotTheirs, Rule(@"\bfailed\b|\bcould not be carried out\b|\bgives? up\b|\bgave up\b|\bwas refused\b|\bbroke off\b|\bbroken off\b"))
        };
        private static readonly Regex Clause = Rule(@"[.,;:]|\b(?:and|but|so|then|while|until|because)\b"), Denied = Rule(@"\b(?:[Nn]o|[Nn]ot|[Nn]one|[Nn]obody|[Nn]ever|[Nn]either|[Nn]or|[Ww]ithout|cannot)\b|n't\b"),
                                      EnemyWord = Rule(@"\b(?:[Ee]nem(?:y|ies)|[Tt]heir|[Bb]andits?)\b"), OurWord = Rule(@"\b(?:[Hh]e|[Hh]is|[Hh]im|[Oo]ur|[Yy]our|[Mm]y)\b"), Capital = Rule(@"\p{Lu}");

        private static Topic? ByItsWords(Line l, string text)
        {
            foreach ((Topic about, int whom, Regex words) in Signs)
                foreach (Match m in words.Matches(text))
                {
                    string before = text.Substring(0, m.Index);
                    Match last = Clause.Matches(before).Cast<Match>().LastOrDefault();
                    if (Denied.IsMatch(last == null ? before : before.Substring(last.Index + last.Length))) continue;
                    int whose = whom == Anyone ? 0 : Whose(l, before.Substring(before.LastIndexOfAny(new[] { '.', ';', ':' }) + 1));
                    if (whom == Theirs && whose >= 0) continue;
                    // who besieges is the enemy when the place is ours; whose place it is, the picture knows
                    if (m.Groups["where"].Success) whose = l.Ours != null ? (l.Ours.Any(o => m.Groups["where"].Value.StartsWith(o, StringComparison.Ordinal)) ? 0 : -1) : -whose;
                    if (whom == NotTheirs && whose < 0) continue;
                    return about;
                }
            return null;
        }

        /// <summary>Whom a sentence speaks of last before something befalls him: 1 one of ours, -1 an enemy, 0 not known (only the game's picture knows our names, Line.Ours).</summary>
        private static int Whose(Line l, string said)
        {
            int ours = -1;
            foreach (string name in (l.Ours ?? new List<string>()).Concat(l.Lord != null ? new[] { l.Lord } : new string[0]))
                if (said.LastIndexOf(name, StringComparison.Ordinal) is int at && at >= 0) ours = Math.Max(ours, at + name.Length);
            if (ours < 0) foreach (Match m in OurWord.Matches(said)) ours = m.Index + m.Length;
            string since = ours >= 0 ? said.Substring(ours) : said;
            if (EnemyWord.IsMatch(since)) return -1;
            bool another = Capital.IsMatch(since);   // a name nearer than ours, or none of ours at all
            return ours >= 0 && !another ? 1 : another && l.Ours != null ? -1 : 0;
        }

        // said beside what an order ended with: the next one, which counted on it, doesn't start; and he is shut in
        private static readonly Regex NextLost = Rule(@"\b(?:[Ii]ts|the) next order (?:does not start|was refused)"), ShutIn = Rule(" stays inside .+? while it is besieged"),
                                      GoesOn = Rule(@" goes on guard at (?<to>.+?)(?: \[|,|\.| until )| (?<to>holds where he is)| stays (?<to>inside .+?) while it is besieged");

        /// <summary>What comes of it for him, beside what happened: the next order that doesn't start, and where he goes on guard. Each is a thing of its own to know, so lines that differ in it stay apart.</summary>
        private static string Then(string text) => (NextLost.IsMatch(text) ? "|next lost" : "") + string.Concat(GoesOn.Matches(text).Cast<Match>().Select(m => "|" + m.Groups["to"].Value).Distinct());

        // a number by itself; one within a name stays
        private static readonly Regex Numbers = Rule(@"(?<![\p{L}\d_])\d[\d.,]*|\ban hour\b"), Many = Rule(@"\b(hour|day|time|lord)s\b"), AfterName = Rule(@"[,;].*$");
        private static string Bare(string text) => Many.Replace(Numbers.Replace(text, "#"), "$1").Replace("an hour", "# hour");

        /// <summary>The name a sentence begins with: words with a capital, and the small ones within it ("Galadriel, Lady of Lothlórien").</summary>
        private static readonly Regex FirstName = Rule(@"^(?!(?:The|A|An|No|After|Your|Enemy|Strength|At|In|All|One|It|Its|His|He)\b)\p{Lu}[\p{L}\p{M}\p{Nd}'’\-]*?(?:,? (?:(?:of|the|son|daughter|de|al|el|ibn|bin) )*\p{Lu}[\p{L}\p{M}\p{Nd}'’\-]*?)*(?='s |’s |,? \p{Ll})");

        /// <summary>What a line says, of what, and whom it names. Worked out once.</summary>
        internal static Reading ReadingOf(Line l)
        {
            if (l.Read != null) return l.Read;
            string text = (l.Text ?? "").Trim();
            Reading r = ReadOut(l, text);
            r.Key += Then(text);
            if (l.News != null && Kinded.TryGetValue(l.News, out Topic kind)) { r.About = kind; r.Key = l.News + "|" + r.Key; }
            else
            {
                // news of two kinds counts as the graver one: an order that was done, but its next one doesn't start; or its lord is shut in
                if (NextLost.IsMatch(text)) r.About = Graver(r.About, Topic.Failed);
                if (ShutIn.IsMatch(text)) r.About = Graver(r.About, Topic.Lost);
            }
            return l.Read = r;
        }

        private static Topic Graver(Topic a, Topic b) => a < b ? a : b;

        private static Reading ReadOut(Line l, string text)
        {
            string Named(Match m, string group) => m.Groups[group].Success ? m.Groups[group].Value.Trim() : null;
            Match end = Ended.Match(text);
            if (end.Success)
            {
                Match order = OrderWords.Match(end.Groups["order"].Value);
                string lord = l.Lord ?? Named(order, "lord"), what = order.Success ? Named(order, "what") : Without(end.Groups["order"].Value, l.Lord);
                return new Reading { About = Round(l, Regex.Split(end.Groups["order"].Value, ", then ")[0], end.Groups["why"].Value), Lord = lord, Key = "ended|" + what + "|" + Bare(Without(end.Groups["why"].Value, lord)) };
            }
            Match over = Over.Match(text);
            if (over.Success)
                return new Reading { About = Round(l, over.Groups["tool"].Value, over.Groups["why"].Value), Lord = Named(over, "lord"), Key = "over|" + over.Groups["tool"].Value + "|" + l.Place + "|" + Bare(Without(over.Groups["why"].Value, Named(over, "lord"))) };
            foreach (Sentence s in Sentences)
            {
                Match m = s.In(text);
                if (!m.Success) continue;
                string at = Named(m, "at"), foe = Named(m, "foe"), friend = Named(m, "friend");
                // no place and no enemy named: the place of his order tells one from another
                return new Reading
                {
                    About = s.About, Lord = Named(m, "lord"),
                    Key = s.Number + "|" + (at == null && foe == null && friend == null ? "@" + l.Place : at + "|" + foe + "|" + friend) + "|" + Named(m, "tool") + "|" + Bare(Without(Named(m, "what") ?? "", Named(m, "lord")))
                };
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
            Topic about = ByItsWords(l, text) ?? (l.Kind == "order_ended" ? Topic.Over : Topic.Other);
            return new Reading { About = about, Lord = first, Key = "said|" + l.Place + "|" + Bare(Without(text, first)) };
        }

        private static string Without(string text, string name) => string.IsNullOrEmpty(name) ? text : text.Replace(name, "");

        /// <summary>The end of a recruiting round is no failed order, whatever ended it, unless its lord was beaten or taken: that is the news of him (lieutenant.news-grave).</summary>
        private static Topic Round(Line l, string order, string why) => !Recruits.IsMatch(order) ? Why(l, why) : WhyBeaten.IsMatch(why) ? Topic.Lords : Topic.Rest;

        private static Topic Why(Line l, string why) => WhyLost.IsMatch(why) ? Topic.Lost : WhyBeaten.IsMatch(why) ? Topic.Lords : WhyFailed.IsMatch(why) ? Topic.Failed : WhyDone.IsMatch(why) ? Topic.Over : ByItsWords(l, why) ?? Topic.Failed;

        /// <summary>Is a sentence among those sorted here (the smoke test asks for every one of the library's)?</summary>
        internal static bool Knows(string text) => !ReadOut(new Line { Text = text }, text).Key.StartsWith("said|", StringComparison.Ordinal);

        // ---------- drawn together ----------

        /// <summary>Is it grave (lieutenant.news-grave)?</summary>
        public static bool Grave(Line l) => ReadingOf(l).About < Topic.Gathering;

        /// <summary>News alike as one line each (lieutenant.news-together): the grave ones first, the gravest kind before the next, and of one kind the newest first; then the newest of the rest.</summary>
        public static List<Group> Together(IEnumerable<Line> lines) => Ordered(Drawn(lines));

        private static List<Group> Ordered(IEnumerable<Group> groups) => groups.OrderBy(g => g.Grave ? g.About : Topic.Gathering).ThenByDescending(g => g.Hours).ToList();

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
                string key = ReadingOf(l).Key;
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
                // one lord by his name: news of him while he led no party has no party with it. The party tells one from another only where nothing names him
                if ((name ?? l.Party) is string who && seen.Add(who)) lords.Add(name ?? IdOf(l.Party));
            }
            string text = newest.Text.Trim(), named = string.Join(", ", lords.Take(MostNames)) + (lords.Count > MostNames ? " and " + (lords.Count - MostNames) + " others" : "");
            string tail = lords.Count > 1 ? " (the same" + (same.Count > lords.Count ? " " + same.Count + " times," : "") + " for " + lords.Count + " lords: " + named + ")"
                        : same.Count > 1 ? " (the same " + same.Count + " times" + (lords.Count == 1 && !text.Contains(lords[0]) ? ", for " + lords[0] : "") + ")"
                        : lords.Count == 1 && !text.Contains(lords[0]) ? " (for " + lords[0] + ")" : "";
            Topic about = ReadingOf(newest).About;
            return new Group { Grave = about < Topic.Gathering, Hours = newest.Hours, Since = same[same.Count - 1].Hours, Count = same.Count, Lords = lords, About = about, Newest = text, Tail = tail, Text = Text.When(newest.Hours) + " · " + text + tail };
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
            Dictionary<Group, string> of = OfWatches(lines);
            return Told(Ordered(of.Keys), g => of[g], "Your watches: ");
        }

        /// <summary>The news of each watch drawn together, with the words that begin its lines.</summary>
        private static Dictionary<Group, string> OfWatches(IEnumerable<KeyValuePair<string, Line>> lines)
        {
            var of = new Dictionary<Group, string>();
            foreach (IGrouping<string, KeyValuePair<string, Line>> watch in lines.GroupBy(kv => kv.Key ?? ""))
                foreach (Group g in Together(watch.Select(kv => kv.Value))) of[g] = "Your watch \"" + watch.Key + "\": ";
            return of;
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
        /// What I am shown of order news that comes at one time (lieutenant.news-for-me): the grave kind alone, drawn together, the gravest first, at most MyLines lines. The last of them says how
        /// many more there are and since when: on fast-forward one bundle can cover many hours.
        /// </summary>
        public static List<string> ForMe(IEnumerable<Line> lines) => Mine(Together(lines).Where(g => g.Grave).ToList(), g => "", "");

        /// <summary>What I am shown of the news of lords whom watches follow, of all kinds and as short (lieutenant.news-watched).</summary>
        public static List<string> WatchedForMe(IEnumerable<KeyValuePair<string, Line>> lines)
        {
            Dictionary<Group, string> of = OfWatches(lines);
            return Mine(Ordered(of.Keys), g => of[g], "Your watches: ");
        }

        private static List<string> Mine(List<Group> groups, Func<Group, string> head, string restHead)
        {
            int whole = groups.Count <= MyLines ? groups.Count : MyLines - 1;
            List<string> told = groups.Take(whole).Select(g => head(g) + Text.When(g.Hours) + " · " + Shortened(g.Newest) + g.Tail).ToList();
            List<Group> left = groups.Skip(whole).ToList();
            if (left.Count > 0) told.Add(restHead + "And " + left.Count + " more since " + Calendar.WhenShort(left.Min(g => g.Since)) + ": " + Kinds(left, g => 1) + ".");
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
