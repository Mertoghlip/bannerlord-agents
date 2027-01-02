using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using BannerlordAgents.BattleRoom;
using BannerlordAgents.WarRoom;
using Newtonsoft.Json.Linq;
using static BattleTests.FirstBattleChecks;

namespace BattleTests
{
    /// <summary>
    /// The battle room's half of battle-retreat (ontology/contracts/battle-retreat.md, 1 to 3): what the enemy's agent reads of a retreat, in its instructions, as a battle opens, in a conversation that begins later and
    /// when it looks back, and that my lieutenant reads what he always read. Written from the contract and the entries alone, without seeing the code; each check begins with the id of the entry it tests, or with
    /// "contract". The sentences stand here as the contract has them, so a changed word shows. Whether the instructions read well is for a reader; the sentences that were found are printed.
    /// </summary>
    internal static class RetreatChecks
    {
        internal static void Run(string root)
        {
            In(root);
            string was = Environment.GetEnvironmentVariable("BANNERLORD_AGENTS_ROOT");
            double grace = Room.OpeningGrace, delay = Room.SessionDelay;
            Room.OpeningGrace = 0.3;
            Room.SessionDelay = 0;
            try
            {
                Program.Part("contract: the texts as they were", AsTheyWere);
                Program.Part("battle-retreat.none-there: the text for a fight to the death in the open", InTheOpen);
                Program.Part("battle-retreat.none-there: the text for a storm", InAStorm);
                Program.Part("contract 2: what all others read of a storm", OthersRead);
                Program.Part("contract 2: the plan of its realm's agent", ThePlan);
                Program.Part("battle-orders.retreat-told: the text where a check lets it retreat", WhereItMay);
                Program.Part("battle-retreat.where-allowed: who gets which", WhoGetsWhich);
                foreach (Case c in All()) Program.Part("battle-retreat.told-at-start: " + c.What, () => ToldAtStart(c));
                Program.Part("battle-retreat.told-at-start: the ordinary messages of a fight in the open", NothingOffered);
                foreach (Case c in Cases().Where(c => c.Looks)) Program.Part("contract, the look back: " + c.What, () => LooksBack(c));
                Program.Part("battle-retreat.told-after: how it ended", HowItEnded);
                Program.Part("contract: my lieutenant's instructions", MyLieutenantsText);
                Program.Part("contract: my lieutenant's messages", MyLieutenantsMessages);
                Program.Part("contract: these checks notice what is wrong", TheyNotice);
            }
            finally
            {
                Claude.Fake = null;
                Room.OpeningGrace = grace;
                Room.SessionDelay = delay;
                Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", was);
            }
        }

        // ---------------------------------------------------------------- what the contract has word for word

        private const string
            Storms = "This battle is fought to the end: a storm has no \"retreat\", and the game's own AI gives it up neither. When it is lost, the fallen and those who panicked and ran are gone, the wounded are taken prisoner, and your lords are caught or get away without a party; the siege is over. Only when men of yours never came in does it go on, with them, the wounded and your lords.",
            Walls = "This battle is fought to the end: a garrison has no \"retreat\". When you lose it the place falls, and nobody of its garrison is left to your side, also not those who ran.",
            Open = "This battle is fought to the end: there is no \"retreat\" here. When you lose it, your whole army is gone from the map: the men who fell, those who ran and those who never came in. Of your lords the wounded are caught, of the others about one in four; whoever gets away has no party any more.",
            MayOpen = "Take the field, and it is yours: the beaten army is gone from the map, and its lords are caught or without a party. Here you may retreat. When your whole army has retreated, the battle is lost and the field is the other side's, with what you came for. Left to you on the map are the men who ran on a \"retreat\" and those who never came in, with their lords. Gone are the fallen, those who were knocked down, for they become prisoners, those who panic and run, about half of your food and goods, some gold and much of your men's courage, and the prisoners you had. A lord who was knocked down stays with his party while it has a healthy man left. When you lose without a retreat, your whole army is gone from the map: the men who fell, those who ran and those who never came in.",
            PlaceFalls = " Men of a besieged castle or town fight on your side, and it falls with this battle.",
            SiegeOver = " Your siege is over then.", EitherWay = " If the siege there is yours, it is over either way.", OverThen = " If the siege there is yours, it is over then.",
            Line_ = "- This battle is fought to the end: there is no \"retreat\" here. It isn't given, neither as an order nor as a next one nor in a written order. Men who panic still run by themselves.",
            StormLine = "- You lead the storm of a castle or town, and a storm is fought to the end. There is no \"retreat\" here: it isn't given, neither as an order nor as a next one nor in a written order, and the game's own AI gives a storm up neither. Men who panic still run by themselves.",
            KeepLine = "- Men of a garrison reach the keep only by running away.", BeforeTheEdge = "Before the field's edge the order ends, and right at the edge it isn't given.", AtTheEdge = "At the field's edge this can turn into flight.",
            OfTheWordInAStorm = "There is no \"retreat\" in this battle: where the word speaks of one, that doesn't hold.", OfStorms = "A storm isn't given up by itself.", OfThisStorm = "A storm isn't given up by itself, and this one is fought to the end.",
            UnlessMoreCome = "the battle is lost at once, unless men of yours are still to come: then it waits for them, until for a minute none of yours has come or left.";
        /// <summary>What a stormer is told of running and losing is another since Jan 2, 2027. Put back, the messages have to give their older mark: so nothing else was changed in them.</summary>
        internal static string AsItWas(string text) => text?.Replace(Storms, "Here you may retreat. Men who run off the field on a \"retreat\" stay with your army on the map, and so do those who never came in, the wounded and your lords. Lost are the fallen and those who panic and run. When your whole army has retreated the storm is called off, and the siege goes on with the men who are left.");
        /// <summary>What every text without a retreat reads otherwise since Jan 2, 2027. Put back, such a text has to give its older mark: so nothing else was changed in it.</summary>
        internal static string BeforeTheWiderRule(string text) => text?.Replace(BeforeTheEdge, AtTheEdge).Replace(UnlessMoreCome, "the battle is lost at once.")
            .Replace("your general fallen, an order that ended", "your general fallen, the losses that your realm's word names, an order that ended")
            .Replace("It binds you like an order. " + OfTheWordInAStorm, "It binds you like an order, and it can name losses at which to retreat. When they are reached you are woken once, and each later message says since when they are passed; what you do then is yours to order.");
        internal const string OfThePlan = "There is no \"retreat\" in this battle, also where this plan speaks of drawing off.";

        private static readonly string[] AnyOfThem = { "Here you may retreat", "This battle is fought to the end: ", "is gone from the map", "Your siege is over then", "falls with it", "falls with this battle", "Take the field, and it is yours", "the storm is called off", "a storm has no", "When it is lost, the fallen" };

        /// <summary>One kind of battle, as the module tells it, and what holds there. That it is the attacker, and what is asked of it for that, is the unit battle-attack's (AttackChecks): here nothing is asked.</summary>
        internal sealed class Case
        {
            public string What, Kind, Side, Means, Text;   // Text: may (it may retreat), walls (a garrison's), open (to the death in the open), storm (it storms: to the death too)
            public bool Siege, Looks;
            /// <summary>Only a check allows a retreat (battle-retreat.lies-still); in the game nothing says so, and then there is none.</summary>
            public bool Allowed => Text == "may";
            public void In(JObject about) { about["kind"] = Kind; about["side"] = Side; about["siege"] = Siege; if (Allowed) about["open_retreat"] = true; }
        }

        internal static List<Case> Cases()
        {
            const string storm = "storm of a castle or town", sally = "sally from a besieged place", camp = "battle at a siege camp";
            Case C(string what, string kind, string side, string means, string text, bool looks = false) => new Case { What = what, Kind = kind, Side = side, Means = means, Text = text, Siege = kind == storm, Looks = looks };
            return new List<Case>
            {
                C("a storm it leads", storm, "attacker", Storms, "storm", true),
                C("its own walls are stormed", storm, "defender", Walls, "walls", true),
                C("in the open, it attacks", "field battle", "attacker", MayOpen, "may", true),
                C("in the open, it defends", "field battle", "defender", Open, "open", true),
                C("it comes out of a besieged place", sally, "attacker", Open + PlaceFalls, "open", true),
                C("I come out of the place it besieges", sally, "defender", Open + SiegeOver, "open", true),
                C("its siege camp is attacked", camp, "defender", Open + SiegeOver, "open", true),
                C("it attacks a siege camp", camp, "attacker", MayOpen + EitherWay, "may"),
                C("at a village, it defends", "battle at a village", "defender", Open, "open"),
                C("a kind nobody has named, it attacks", "something else", "attacker", Open, "open"),
                C("no word for the kind", null, "defender", Open, "open")
            };
        }
        /// <summary>The kinds that came later. My lieutenant's mark (Messages_) was taken over those above, so these stand apart.</summary>
        internal static List<Case> All() => Cases().Concat(new[]
        {
            new Case { What = "in the open, it attacks, as the game has it", Kind = "field battle", Side = "attacker", Means = Open, Text = "open", Looks = true }, new Case { What = "it attacks a siege camp, as the game has it", Kind = "battle at a siege camp", Side = "attacker", Means = Open + OverThen, Text = "open" },
            new Case { What = "at a village, it attacks, as the game has it", Kind = "battle at a village", Side = "attacker", Means = Open, Text = "open" },
            new Case { What = "at a village, it attacks", Kind = "battle at a village", Side = "attacker", Means = MayOpen, Text = "may" }, new Case { What = "no word for the kind, it attacks", Side = "attacker", Means = Open, Text = "open" },
            new Case { What = "in the open, no word for its side", Kind = "field battle", Means = Open, Text = "open" }
        }).ToList();

        // ---------------------------------------------------------------- the texts

        /// <summary>What Room.Instructions gives for these; null when it can't be asked so.</summary>
        internal static string Text(string language, bool? garrison = null, bool? retreat = null, JObject attack = null, bool storm = false)
        {
            object[] given = null;
            MethodInfo m = typeof(Room).GetMethods(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public).Where(x => x.Name == "Instructions" && x.GetParameters().FirstOrDefault()?.ParameterType == typeof(string)).OrderBy(x => x.GetParameters().Length).FirstOrDefault(x =>
            {
                ParameterInfo[] p = x.GetParameters();
                if (p.Length < (retreat != null ? 3 : garrison != null ? 2 : 1) || p.Skip(1).Any(q => q.ParameterType != typeof(bool) && q.ParameterType != typeof(JObject)) || storm && p.All(q => q.Name != "storm")) return false;
                given = p.Select((q, i) => i == 0 ? language : q.ParameterType == typeof(JObject) ? attack : i == 1 && garrison != null ? garrison : i == 2 && retreat != null ? retreat : storm && q.Name == "storm" ? true : q.HasDefaultValue ? q.DefaultValue : null).ToArray();
                return given.Zip(p, (g, q) => g != null || q.ParameterType == typeof(JObject)).All(x => x) && (attack == null || p.Any(q => q.ParameterType == typeof(JObject)));
            });
            return m == null ? null : (string)m.Invoke(null, given);
        }

        private static string Of(string text, string language = "English") => text == "may" ? Room.Instructions(language) : text == "walls" ? Text(language, true) : text == "storm" ? Text(language, false, false, null, true) : Text(language, false, false);

        internal static string Lines(string text) => (text ?? "").Replace("\r", "");
        /// <summary>
        /// What both read otherwise since Jan 1, 2027 (crossings, and places in battles where nobody is set down). Put back, each text has to give its older mark: so nothing else was changed in it.
        /// </summary>
        internal static string BeforeTheCrossings(string text) => Regex.Replace(Regex.Replace(text ?? "", "^- (\"The bridge\", \"the ford\" or|In \"say\" a crossing goes by).*\n", "", RegexOptions.Multiline), "^In some battles I place nobody, in a sortie.*\n\n", "", RegexOptions.Multiline)
            .Replace(" In some battles nobody is set down at all; your message says so then.", "").Replace("places become marches, and where the same answer has an order for that formation, the order counts.", "places become marches.")
            .Replace(" The crossings your message names, and their ends, can stand as \"at\" in the same way: \"crossing 1\", \"crossing 1, near end\", \"crossing 1, far end\".", "")
            .Replace("\"mark\": [\"<spot, line, crossing or end of a crossing>\"]", "\"mark\": [\"<spot>\"]")
            .Replace(" A crossing and its ends can be marked like a spot, by their names in your message. A name that isn't known is told to me and to you; when none of those you gave is known, the marks stay.", "")
            .Replace("woods, water, crossings, where", "woods, water, bridges, where").Replace("woods, water, where", "woods, water, bridges, where");
        /// <summary>A short mark of a text: any other word in it gives another one.</summary>
        internal static string Mark(string text)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(BeforeTheCrossings(Lines(text)).Trim()))).Replace("-", "").Substring(0, 24).ToLowerInvariant();
        }

        /// <summary>It is taught of its realm's word alike in every battle; where there is no retreat, the word itself says that its losses don't hold (contract battle-word, 5).</summary>
        private const string OfTheWord = "It binds you like an order, and it can name losses at which to retreat.";

        private static readonly Regex Retreat = new Regex(@"\bretreat\w*\b", RegexOptions.IgnoreCase), Around = new Regex(@"\bretreat\w*\b|\bkeep\b|lords' hall|\brun(s|ning)?\b|\bran\b|new men|called off|calls? it off|declared|decided|another order|comes in|come in|come again|turns? round|to the end", RegexOptions.IgnoreCase);

        /// <summary>The sentences that offer an order to retreat: those that name it and don't say that there is none.</summary>
        internal static string[] Offers(string text) => Sentences(Lines(text)).Where(s => s.Contains("\"retreat\"") && !Regex.IsMatch(s, "(there is|has|have|is|with) no( order)? \"retreat\"|\"retreat\" (is refused|isn't|doesn't exist|is not)", RegexOptions.IgnoreCase) || Regex.IsMatch(s, @"\bretreat\b[^.""]*: nothing")).ToArray();

        /// <summary>The heading a line of the text stands under.</summary>
        private static string Under(string text, Func<string, bool> line)
        {
            string[] all = Lines(text).Split('\n');
            int at = Array.FindIndex(all, l => line(l));
            for (int i = at; i >= 0; i--) if (all[i].StartsWith("#")) return all[i].TrimStart('#', ' ').Trim();
            return at < 0 ? "no such line" : "no heading";
        }

        // Taken on Dec 28, 2026, from what the agent and my lieutenant read before this unit was built, and anew on Dec 30, when the word of the realm's agent, losses(x) and what a strike counts came in, and nothing else (compared sentence by sentence). Whoever changes one of these texts on purpose puts the new mark here, which the failed check names.
        private const string GarrisonEnglish = "a59083338af675e992aff7c7", GarrisonGerman = "723ea143c5da1364c7fca089", MineEnglish = "bfd400af6529aa74c9ff16f1", MineGerman = "4b018d89d5037ab44b9798b0";
        private const int OnlyTheGarrisons = 8;
        private const string NewMark = " If the text was changed on purpose, this mark takes the old one's place in this file: ";

        private static void AsTheyWere()
        {
            foreach ((string language, string mark) in new[] { ("English", GarrisonEnglish), ("German", GarrisonGerman) })
            {
                string garrison = Text(language, true), plain = Room.Instructions(language);
                Check(Mark(BeforeTheWiderRule(garrison)) == mark, "contract, what it reads: the text for its own stormed walls is word for word the one it had, but for the edge, the word's losses and the men still to come, " + language + "." + NewMark + Mark(BeforeTheWiderRule(garrison)));
                Check(plain == Text(language, false), "contract, what it reads: without a word on the garrison it is the text for no garrison, " + language);
                Check(Text(language, false, true) != null && plain == Text(language, false, true), "contract, what it reads: and without a word on the retreat the one that offers it, " + language + " (" + (Text(language, false, true) == null ? "the text can't be asked for that way yet" : "compared") + ")");
                Check(Text(language, true, true) != null && garrison == Text(language, true, true), "contract, what it reads: the same for its stormed walls, " + language);
                string[] offers = Offers(plain);
                Check(offers.Length > 0 && plain != garrison, "contract, what it reads: where it attacks in the open it is offered \"retreat\" as before, " + language + " (" + Words(offers.Select(Short)) + ")");
            }
            string text = Room.Instructions("English"), walls = BeforeTheWiderRule(Text("English", true)) ?? "";   // but for what every text without a retreat reads otherwise
            string[] more = Sentences(Lines(text)).Except(Sentences(Lines(walls))).ToArray(), less = Sentences(Lines(walls)).Except(Sentences(Lines(text))).ToArray();
            Check(more.All(s => Around.IsMatch(s)), "contract, what it reads: what only the one that may retreat reads is about the retreat, its end and the keep, nothing else was touched (" + Words(more.Where(s => !Around.IsMatch(s)).Select(Short)) + ")");
            Check(less.Length == OnlyTheGarrisons, "contract, what it reads: and besides the " + OnlyTheGarrisons + " sentences that only a garrison read before, nothing got lost that it reads (" + less.Length + ": " + string.Join("; ", less.Select(Short)) + ")");
        }

        /// <summary>What is wrong with a text for a fight to the death in the open, held against the one that offers a retreat and the garrison's.</summary>
        private static List<string> Faults(string open, string plain, string garrison)
        {
            var faults = new List<string>();
            if (string.IsNullOrEmpty(open)) { faults.Add("there is no such text"); return faults; }
            foreach (string s in Offers(open)) faults.Add("it offers one: " + Short(s));
            open = BeforeTheWiderRule(open); garrison = BeforeTheWiderRule(garrison);   // what every text without a retreat reads otherwise is looked at by OthersRead
            string[] all = Lines(open).Split('\n');
            int lines = all.Count(l => l.Trim() == Line_);
            if (lines != 1) faults.Add("the contract's line stands there " + lines + " times");
            else
            {
                string where = Under(open, l => l.Trim() == Line_), end = Under(plain, l => TheEnd.IsMatch(l));
                if (where != end) faults.Add("the line stands under \"" + where + "\" and not in the part on the end, \"" + end + "\"");
            }
            string rest = string.Join("\n", all.Where(l => l.Trim() != Line_));
            foreach (string s in Sentences(rest).Where(s => Regex.IsMatch(s, @"\b(every formation|whole army|all)\b[^.]*\bretreat|\bretreat\b[^.]*\b(whole army|every formation)\b", RegexOptions.IgnoreCase))) faults.Add("it tells of a full retreat: " + Short(s));
            foreach (string s in Sentences(rest).Except(Sentences(Lines(plain))).Where(s => Regex.IsMatch(s, @"\bgarrison", RegexOptions.IgnoreCase))) faults.Add("it speaks of a garrison: " + Short(s));
            var walls = new HashSet<string>(Sentences(Lines(garrison)));   // it reads the same things without a retreat already: "stop" never ends by itself, and the like
            foreach (string s in Sentences(rest).Except(Sentences(Lines(plain))).Where(s => !Around.IsMatch(s) && !walls.Contains(s))) faults.Add("a sentence nobody else reads: " + Short(s));
            foreach (string s in Sentences(Lines(plain)).Except(Sentences(rest)).Where(s => !Around.IsMatch(s) || walls.Contains(s))) faults.Add("lost: " + Short(s));
            string gap = Regex.Match(open, @"\{\{[^{}""]+\}\}").Value;
            if (gap.Length > 0) faults.Add("left unfilled: " + gap);
            if (Lines(open).Trim() == Lines(garrison ?? "").Trim()) faults.Add("it is the garrison's");
            return faults;
        }
        /// <summary>The line that says when a battle is lost: the part on the end is the one it stands in.</summary>
        private static readonly Regex TheEnd = new Regex(@"\b(every man|whole army|everybody)\b.*\brun\w*\b.*\bthe battle is lost\b", RegexOptions.IgnoreCase);

        private static void InTheOpen()
        {
            foreach (string language in new[] { "English", "German" })
            {
                string open = Text(language, false, false), plain = Room.Instructions(language), garrison = Text(language, true);
                Check(open != null && open.Length > 10000, "contract, what it reads: there is a text for a fight to the death in the open, " + language + " (" + (open == null ? "none" : open.Length + " characters") + ")");
                if (open == null) continue;
                List<string> faults = Faults(open, plain, garrison);
                Check(faults.Count == 0, "battle-retreat.none-there: it offers no \"retreat\" anywhere, has the contract's line in the part on the end (\"" + Under(open, l => l.Trim() == Line_) + "\"), says nothing of a garrison, and lacks nothing else, " + language + " (" + Words(faults) + ")");
                string[] still = Sentences(Lines(open)).Where(s => Retreat.IsMatch(s) && !Line_.Contains(s) && !OfTheWordInAStorm.Contains(s)).ToArray();
                Check(still.Length == 0, "battle-retreat.none-there: besides that line and the one on its realm's word it stands nowhere in it, " + language + " (" + Words(still.Select(Short)) + ")");
                Check(open.Contains("in German.") == (language == "German"), "contract, what it reads: the rule on the language it writes in stays, " + language);
            }
        }

        /// <summary>What is wrong with a text for the one that storms, held against the one for a fight to the death in the open.</summary>
        private static List<string> StormFaults(string storm, string open)
        {
            var faults = new List<string>();
            if (string.IsNullOrEmpty(storm)) { faults.Add("there is no such text"); return faults; }
            foreach (string s in Offers(storm)) faults.Add("it offers one: " + Short(s));
            string[] all = Lines(storm).Split('\n').Select(l => l.Trim()).ToArray();
            void Once(string what, int n) { if (n != 1) faults.Add(what + " stands there " + n + " times"); }
            Once("the contract's line on a storm", all.Count(l => l == StormLine));
            Once("the line on the keep", all.Count(l => l.StartsWith(KeepLine)));
            Once("what falling back does before the field's edge", Times(Lines(storm), BeforeTheEdge));
            Once("that this storm is fought to the end", Times(Lines(storm), OfThisStorm));
            Once("that the battle waits for men still to come", Times(Lines(storm), UnlessMoreCome));
            Once("that no word brings a retreat", Times(Lines(storm), OfTheWordInAStorm));
            foreach (string not in new[] { AtTheEdge, OfStorms, Line_, "losses at which to retreat", "the losses that your realm's word names" }) if (storm.Contains(not)) faults.Add("it still says: " + not);
            string rest = string.Join("\n", all.Where(l => l != StormLine));
            string[] still = Sentences(rest).Where(s => Retreat.IsMatch(s) && !OfTheWordInAStorm.Contains(s) && !s.Contains(OfTheWordInAStorm)).ToArray();
            foreach (string s in still) faults.Add("it speaks of one: " + Short(s));
            // beside that it reads what every other fight to the death reads, and nothing else
            var mine = new HashSet<string>(Sentences(rest)); var theirs = new HashSet<string>(Sentences(Lines(open)));
            foreach (string s in theirs.Where(s => !mine.Contains(s) && !AboutIt.IsMatch(s))) faults.Add("lost: " + Short(s));
            foreach (string s in mine.Where(s => !theirs.Contains(s) && !AboutIt.IsMatch(s))) faults.Add("nobody else reads: " + Short(s));
            string gap = Regex.Match(storm, @"\{\{[^{}""]+\}\}").Value;
            if (gap.Length > 0) faults.Add("left unfilled: " + gap);
            return faults;
        }
        private static readonly Regex AboutIt = new Regex(@"\bretreat|\bkeep\b|lords' hall|\bloss(es)?\b|field's edge|to the end|\brun(s|ning)? away\b|panic|\bthe word\b|\blike an order\b|\breached\b|neither as an order|the battle is lost at once|given up by itself", RegexOptions.IgnoreCase);

        private static void InAStorm()
        {
            foreach (string language in new[] { "English", "German" })
            {
                string storm = Of("storm", language), open = Of("open", language);
                List<string> faults = StormFaults(storm, open);
                Check(faults.Count == 0, "battle-retreat.none-there: the text for the one that storms offers no \"retreat\" anywhere, has the contract's sentences, keeps the line on the keep and lacks nothing else, " + language + " (" + Words(faults) + ")");
                if (storm == null || open == null) continue;
                Check(storm != open && storm != Of("walls", language) && storm != Of("may", language), "contract 2: it is a text of its own, " + language);
                Check(storm.Contains("in German.") == (language == "German"), "contract, what it reads: the rule on the language it writes in stays, " + language);
                Console.WriteLine("  what only a stormer reads, " + language + ": " + Words(Sentences(Lines(storm)).Except(Sentences(Lines(open)))) + " ... and doesn't: " + Words(Sentences(Lines(open)).Except(Sentences(Lines(storm)))));
            }
            // the check notices what is wrong
            string right = Of("storm"), death = Of("open");
            if (right == null) return;
            foreach (var (what, text) in new[]
            {
                ("the one for the open", death), ("the one that offers a retreat", Of("may")), ("the garrison's", Of("walls")), ("one without its line", right.Replace(StormLine, "")), ("one that can flee at the edge", right.Replace(BeforeTheEdge, AtTheEdge)), ("one without the keep", right.Replace(KeepLine, "- ")),
                ("one that offers it", right + "\n- {\"do\": \"retreat\"} takes them off the field"), ("one that names losses", right + "\n- It can name losses at which to retreat."), ("one that lost a sentence", right.Replace(Sentences(Lines(right)).First(s => s.Length > 60 && !AboutIt.IsMatch(s)), ""))
            })
                Check(StormFaults(text, death).Count > 0, "contract: these checks notice " + what + " (" + Words(StormFaults(text, death).Take(2)) + ")");
        }

        /// <summary>All others read of storms and of falling back what they always did, my lieutenant too.</summary>
        private static void OthersRead()
        {
            foreach (string language in new[] { "English", "German" })
            {
                foreach (string which in new[] { "may", "open", "walls", "storm" })
                {
                    string text = Lines(Of(which, language));
                    if (which != "storm") Check(Times(text, OfStorms) == 1 && !text.Contains(OfThisStorm) && !text.Contains("You lead the storm"), "contract 2: " + which + ", " + language + ": of storms it reads what it always did, and nothing of one of its own");
                    bool may = which == "may";
                    foreach (var (what, has, lacks) in new[] { ("of falling back at the field's edge", BeforeTheEdge, AtTheEdge), ("that the battle waits for men still to come", UnlessMoreCome, "the battle is lost at once."), ("that no word brings a retreat", OfTheWordInAStorm, "losses at which to retreat") })
                        Check(Times(text, may ? lacks : has) == 1 && !text.Contains(may ? has : lacks), "contract 2: " + which + ", " + language + ": " + what + " it reads what holds where there is " + (may ? "a retreat" : "none") + " (" + Times(text, has) + ", " + Times(text, lacks) + ")");
                    Check(text.Contains("the losses that your realm's word names") == may, "contract battle-word 6: " + which + ", " + language + ": of being woken for losses in the word it reads only where there is a retreat");
                }
                string mine = Lines(Role.For("lieutenant").Instructions(language));
                Check(Times(mine, OfStorms) == 1 && Times(mine, AtTheEdge) == 1 && !mine.Contains("fought to the end") && !mine.Contains(UnlessMoreCome) && !mine.Contains(BeforeTheEdge) && !mine.Contains("You lead the storm"), "contract 2: my lieutenant reads nothing of it, " + language);
            }
        }

        /// <summary>The plan can speak of drawing off: right behind it stands that there is none, wherever a message shows it.</summary>
        private static void ThePlan()
        {
            const string head = "THE PLAN OF YOUR REALM'S AGENT FOR THE CAMPAIGN", plan = "Storm Osgiliath, and draw off when it gets hard.";
            string folder = New("realm");
            File.WriteAllText(Path.Combine(folder, "pages.json"), new JObject { ["plan/the-plan"] = new JObject { ["text"] = plan, ["date"] = "Autumn 3, 1089, 14:00", ["why"] = "w", ["by"] = "you", ["hours"] = 100.0 } }.ToString());
            JObject With(Case c, int n, string kind)
            {
                JObject w = A(c, "enemy", n, kind);
                if (w["about"] is JObject about) { about["plan_folder"] = folder; about["hours"] = 100.0; about["realm_agent"] = true; }
                return w;
            }
            // right behind it: the next line that isn't empty
            string Behind(string message) { string[] l = Lines(message).Split('\n'); int at = Array.FindLastIndex(l, x => x.Contains(plan)); return at < 0 ? null : l.Skip(at + 1).FirstOrDefault(x => x.Trim().Length > 0)?.Trim(); }
            foreach (Case c in All())
            {
                bool none = !c.Allowed;
                using var t = new Talking("enemy") { Reply = m => Session(m) ? "{\"notes\": \"n\", \"summary\": \"S\"}" : null };
                string one = t.Ask(With(c, 1, "opening"));
                Check(one.Contains(head) && one.Contains(plan) && (Behind(one) == OfThePlan) == none && Times(one, OfThePlan) == (none ? 1 : 0), "contract 2: " + c.What + ": the plan in the first message is " + (none ? "followed by the line that there is no retreat" : "shown as ever, without a word on it") + " (" + (Behind(one) ?? "no plan") + ")");
                t.Ask(With(c, 2, "fight"));
                t.Tokens = 190000; t.Ask(With(c, 3, "event")); t.Tokens = 5000;
                string anew = t.Ask(With(c, 4, "event"));
                Check(!anew.Contains(plan) ? !anew.Contains(OfThePlan) : (Behind(anew) == OfThePlan) == none, "contract 2: " + c.What + ": and so in a conversation that begins later (" + (anew.Contains(plan) ? Behind(anew) : "no plan in it") + ")");
                if (none) Check(anew.Contains(plan), "contract 2: a conversation that begins later shows the plan, so that this can be seen at all");
                string back = LookBack(t, "they won", null);
                Check(back != null && (!back.Contains(plan) ? !back.Contains(OfThePlan) : (Behind(back) == OfThePlan) == none), "contract 2: " + c.What + ": and so where the look back shows it (" + (back == null ? "no look back" : back.Contains(plan) ? Behind(back) : "no plan in it") + ")");
            }
            // a realm that has written none
            using (var t = new Talking("enemy"))
            {
                JObject w = With(Cases()[0], 1, "opening"); w["about"]["plan_folder"] = New("empty");
                string one = t.Ask(w);
                Check(one.Contains("has written no plan yet") || !one.Contains(OfThePlan), "contract 2: a storm, and its realm has written no plan: what is said makes sense (" + (Part(one, head) ?? "no such part").Replace("\n", " / ") + ")");
            }
        }

        private static void WhereItMay()
        {
            string plain = Room.Instructions("English"), open = Text("English", false, false);
            string[] all = Sentences(Lines(plain)).ToArray();
            void Told(string what, params string[] words)
            {
                bool Has(string s) => words.All(w => Regex.IsMatch(s, w, RegexOptions.IgnoreCase));
                string found = all.Where(Has).OrderBy(s => s.Length).FirstOrDefault() ?? all.Zip(all.Skip(1), (a, b) => a + " " + b).Where(Has).OrderBy(s => s.Length).FirstOrDefault() ?? all.Zip(all.Skip(1), (a, b) => a + " " + b).Zip(all.Skip(2), (a, b) => a + " " + b).Where(Has).OrderBy(s => s.Length).FirstOrDefault();
                Check(found != null, "battle-orders.retreat-told: where it may retreat it reads " + what + " (" + (found ?? "not found; of a retreat it reads: " + Words(all.Where(s => Retreat.IsMatch(s)).Select(Short))) + ")");
                Match advice = Regex.Match(found ?? "", @"\b(should|ought|better|best to|avoid|beware|make sure|you must|wise|advisable)\b", RegexOptions.IgnoreCase);
                if (found != null) Check(!advice.Success, "battle-retreat.told-at-start: as a fact, not as advice (" + (advice.Success ? advice.Value : "no word of it") + ")");
            }
            Told("how soon the battle is lost when its whole army runs", @"\b(every man|whole army|everybody|everyone)\b", @"\b(run\w*|retreat\w*)\b", @"\bseconds?\b|\bat once\b", @"\blost\b");
            Told("that no new men arrive while every formation is on a retreat", @"\bno new men\b", @"\b(every|all)\b[^.]*\bformations?\b", @"\bretreat\b");
            Told("that whoever has just come runs too", @"\bjust (come|arrived)\b", @"\b(runs?|goes?|retreats?)\b[^.]*\b(too|with (it|them)|as well)\b");
            Told("that they come again with another order to one of them", @"\b(again|arrive|come)\b", @"\b(another|other|new|any) order\b", @"\bone of (them|these|its|your)\b|\bany formation\b|\ba formation\b", @"\bnew men\b|\bcome again\b");
            Told("that nothing calls it off once the battle is declared lost, the men run on and nobody comes in", @"\bdeclared\b", @"\bnothing\b[^.]*\b(calls?|stops?|ends?|turns?)\b|\bcan't be called off\b", @"\b(runs?|goes?) on\b", @"\bnobody\b[^.]*\bcomes?\b|\bno new men\b|\bno one\b[^.]*\bcomes?\b");
            Check(!all.Any(s => s.Contains("fought to the end")), "battle-retreat.where-allowed: and nothing of a fight to the end");
            Check(open == null || open != plain, "battle-retreat.two-kinds: a fight to the death reads otherwise");
        }

        // ---------------------------------------------------------------- who gets which

        /// <summary>A wake of this kind of battle.</summary>
        private static JObject A(Case c, string side, int n, string kind)
        {
            JObject g = Ground(null);
            g["siege"] = c.Siege;
            JObject w = side == "enemy" ? kind == "event" ? Event(n) : Wake(n, kind, g) : kind == "opening" ? Wake(n, kind, null) : Mine(n, g);
            if (side == "lieutenant" && kind == "opening") w["war"] = "the war stands well";
            if (w["about"] is JObject about) c.In(about);
            return w;
        }

        private static string Given(Talking t) { string file = Path.Combine(t.Folder, "instructions.md"); return File.Exists(file) ? File.ReadAllText(file) : null; }
        private static string Which(string text) => text == null ? "none at all" : Lines(text) == Lines(Of("may")) ? "the one that offers a retreat" : Lines(text) == Lines(Of("walls")) ? "the garrison's" : Lines(text) == Lines(Of("storm")) ? "the stormer's" : Lines(text) == Lines(Of("open")) ? "the one for a fight to the death in the open" : "one of its own, " + text.Length + " characters";
        private static bool Right(string text, string which) => Of(which) != null && text != null && Lines(text) == Lines(Of(which));

        private static void WhoGetsWhich()
        {
            foreach (JToken says in new JToken[] { null, false, JValue.CreateNull() })
                foreach (Case c in All().Where(c => c.Allowed))
                {
                    using var t = new Talking("enemy");
                    JObject w = A(c, "enemy", 1, "opening");
                    if (says == null) ((JObject)w["about"]).Remove("open_retreat"); else w["about"]["open_retreat"] = says;
                    string one = t.Ask(w);
                    Check(Right(Given(t), "open") && !one.Contains("you may retreat") && one.Contains("This battle is fought to the end: there is no \"retreat\" here."), "battle-retreat.every-battle: " + c.What + ", and about.open_retreat is " + (says == null ? "missing, as in the game" : says.ToString(Newtonsoft.Json.Formatting.None)) + ": to the death (" + Which(Given(t)) + ")");
                }
            MethodInfo by = typeof(Role).GetMethods(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).FirstOrDefault(m => m.Name == "Instructions" && m.GetParameters().Length == 2 && m.GetParameters()[1].ParameterType == typeof(Battle));
            Check(by != null, "contract, what it reads: a role chooses its text by the battle");
            foreach (Case c in All())
                foreach (bool opening in new[] { true, false })
                {
                    using var t = new Talking("enemy");
                    t.Ask(A(c, "enemy", 1, opening ? "opening" : "fight"));
                    string text = Given(t);
                    Check(Right(text, c.Text), "battle-retreat.where-allowed: " + c.What + ", " + (opening ? "as the battle opens" : "when the opening's wake was lost") + ": the agent is given " + (c.Text == "may" ? "the text that offers a retreat" : c.Text == "walls" ? "the garrison's" : c.Text == "storm" ? "the stormer's" : "the one for a fight to the death in the open") + " (" + Which(text) + ")");
                    if (opening) continue;
                    t.Tokens = 190000;
                    t.Ask(A(c, "enemy", 2, "event"));
                    t.Tokens = 5000;
                    t.Ask(A(c, "enemy", 3, "event"));
                    text = Given(t);
                    Check(Right(text, c.Text), "battle-retreat.where-allowed: " + c.What + ": the same when its conversation begins anew (" + Which(text) + ")");
                    if (by == null) continue;
                    string dir = New("asked");
                    var b = new Battle(dir);
                    b.Take(1, A(c, "enemy", 1, "opening"));
                    foreach (string language in new[] { "English", "German" })
                        Check(Of(c.Text, language) != null && (string)by.Invoke(Role.Enemy, new object[] { language, b }) == Of(c.Text, language), "contract, what it reads: asked for this battle its role gives that text, " + c.What + ", " + language + " (" + Which((string)by.Invoke(Role.Enemy, new object[] { language, b })) + ")");
                }
        }

        // ---------------------------------------------------------------- what is told as a battle opens

        private const string Heading = "THE BATTLE";
        private static int Times(string text, string words) { int n = 0; for (int i = 0; (i = (text ?? "").IndexOf(words, i, StringComparison.Ordinal)) >= 0; i += words.Length) n++; return n; }

        /// <summary>What is wrong with a message that has to say what losing brings; null when nothing is.</summary>
        internal static string Wrong(string message, string means)
        {
            string part = Part(message, Heading);
            if (part == null) return "there is no part " + Heading;
            string[] about = Lines(message).Split('\n').Where(l => AnyOfThem.Any(l.Contains)).ToArray();
            if (about.Length == 0) return "nothing is said of it; the part ends with: " + Short(part.Split('\n').Last());
            if (part.Split('\n').Count(l => l.Trim() == means) != 1) return "not word for word on a line of its own in that part: " + string.Join(" / ", about);
            return about.Length == 1 ? null : about.Length + " lines speak of it: " + string.Join(" / ", about.Select(Short));
        }
        internal static string Fine(string message, string means) => Wrong(message, means) ?? "word for word";
        private static bool Silent(string message) => !AnyOfThem.Any(message.Contains);
        private static string Said(string message) => Lines(message).Split('\n').FirstOrDefault(l => AnyOfThem.Any(l.Contains)) ?? "nothing";

        private static void ToldAtStart(Case c)
        {
            // from the opening on
            using (var t = new Talking("enemy"))
            {
                string one = t.Ask(A(c, "enemy", 1, "opening")), two = t.Ask(A(c, "enemy", 2, "field")), three = t.Ask(A(c, "enemy", 3, "event"));
                Check(Wrong(one, c.Means) == null, "battle-retreat.told-at-start: " + c.What + ": as the battle opens it is told whether it may retreat, and what running and losing bring (" + Fine(one, c.Means) + ")");
                Check(Silent(two) && Silent(three), "battle-retreat.told-at-start: " + c.What + ": and in no later message of that conversation (" + Said(two) + " / " + Said(three) + ")");
                t.Start();
                string goes = t.Ask(A(c, "enemy", 4, "event"));
                Check(goes.Contains(Heading + "\n") ? Wrong(goes, c.Means) == null : Silent(goes), "contract, what it reads: " + c.What + ": the program was closed and started again, and the conversation goes on: it isn't told twice (" + Said(goes) + ")");
            }
            // the opening's wake was lost; the conversation grows too long; one can't be carried on
            using (var t = new Talking("enemy"))
            {
                string one = t.Ask(A(c, "enemy", 1, "fight"));
                Check(Wrong(one, c.Means) == null, "battle-retreat.told-at-start: " + c.What + ": the first message comes only with the fight: it has it (" + Fine(one, c.Means) + ")");
                t.Tokens = 190000;
                t.Ask(A(c, "enemy", 2, "event"));
                t.Tokens = 5000;
                string anew = t.Ask(A(c, "enemy", 3, "event")), after = t.Ask(A(c, "enemy", 4, "event"));
                Check(anew.Contains(Heading + "\n") && Wrong(anew, c.Means) == null, "battle-retreat.told-at-start: " + c.What + ": a conversation that begins later in the battle is told, too (" + Fine(anew, c.Means) + ")");
                Check(Silent(after), "battle-retreat.told-at-start: " + c.What + ": and once (" + Said(after) + ")");
                t.Fails = 1;
                string again = t.Ask(A(c, "enemy", 5, "event"));
                Check(again.Contains(Heading + "\n") && Wrong(again, c.Means) == null, "battle-retreat.told-at-start: " + c.What + ": so is one that begins because the last can't be carried on (" + Fine(again, c.Means) + ")");
            }
        }

        /// <summary>Not a word in the messages themselves offers what isn't there.</summary>
        private static void NothingOffered()
        {
            foreach (Case c in All().Where(c => c.Text != "may"))
            {
                using var t = new Talking("enemy");
                t.Ask(A(c, "enemy", 1, "opening")); t.Ask(A(c, "enemy", 2, "field")); t.Ask(A(c, "enemy", 3, "fight")); t.Ask(A(c, "enemy", 4, "event"));
                string[] offers = t.Messages.SelectMany(m => Lines(m).Split('\n')).Where(l => l.Trim() != c.Means && Regex.IsMatch(l, "\\bretreat\\b", RegexOptions.IgnoreCase)).ToArray();
                Check(t.Messages.Count == 4 && offers.Length == 0, "battle-retreat.none-there: " + c.What + ": in its messages the word stands nowhere else (" + t.Messages.Count + " messages; " + Words(offers.Select(Short)) + ")");
            }
        }

        // ---------------------------------------------------------------- the look back

        private const string Ended = "HOW IT ENDED";
        internal static bool Session(string message) => Regex.IsMatch(message, "session after it|THE SESSION FOR");

        /// <summary>The battle is over, with this in over.json as the retreat; older: a module which doesn't know it. Gives what the agent is asked then.</summary>
        internal static string LookBack(Talking t, string result, JToken retreat, bool older = false, JToken saved = null)
        {
            var over = new JObject { ["t"] = 812.4, ["result"] = result, ["recording"] = null };
            if (!older) { over["retreat"] = retreat; over["saved"] = saved; }
            Disk.Replace(Path.Combine(t.Folder, "over.json"), over.ToString());
            for (int i = 0; i < 3; i++) t.Settle();
            return t.Messages.LastOrDefault(Session);
        }

        private static Talking Fought(Case c)
        {
            var t = new Talking("enemy") { Reply = m => Session(m) ? "{\"notes\": \"it is over\", \"summary\": \"S\"}" : null };
            Fights(t, c);
            return t;
        }
        private static void Fights(Talking t, Case c) { t.Ask(A(c, "enemy", 1, "opening")); t.Ask(A(c, "enemy", 2, "field")); t.Ask(A(c, "enemy", 3, "event")); }

        /// <summary>The next call brings nothing: the session after the battle is held later.</summary>
        private static void Gone(Talking t)
        {
            bool once = false;
            t.Brings = m => { if (once) return null; once = true; return new CallResult { Error = "no answer: No conversation found", Died = true }; };
        }

        /// <summary>What a session for several battles says of one of them.</summary>
        private static string Of1(string message, string battle)
        {
            string[] parts = Regex.Split(Lines(message), "(?m)^=== BATTLE (.+) ===$");
            int at = Array.IndexOf(parts, battle);
            return at < 0 ? null : parts[at + 1];
        }

        /// <summary>It looks back in the conversation of the battle, which it knows. A battle whose session couldn't be held is looked back at after the next one, and in that conversation it is told of anew.</summary>
        private static void LooksBack(Case c)
        {
            foreach ((string how, Action<Talking> before) in new (string, Action<Talking>)[]
            {
                ("right after the battle", t => { }), ("in a conversation that has grown long", t => { t.Tokens = 190000; t.Ask(A(c, "enemy", 4, "event")); }), ("after the program was closed and started again", t => t.Start())
            })
            {
                using Talking t = Fought(c);
                before(t);
                string message = LookBack(t, "they won", null);
                bool tells = message?.Contains(Heading + "\n") == true;
                Check(message != null && (tells ? Wrong(message, c.Means) == null : Silent(message)), "contract, the look back: " + c.What + ", " + how + ": " + (tells ? "it is told of the battle anew, and this with it" : "it knows the battle, and isn't told again") + " (" + (message == null ? "no look back" : tells ? Fine(message, c.Means) : Said(message)) + ")");
            }
            const string One = "20260101-100000", Two = "20260101-120000";
            Case next = Cases().First(o => o.Means != c.Means);
            using (Talking t = Fought(c))
            {
                Gone(t);
                LookBack(t, "they won", c.Text == "may" ? Lost : null);
                t.Battle = Two;
                Fights(t, next);
                string message = LookBack(t, "you won", null), older = Of1(message, One), newer = Of1(message, Two);
                Check(older != null && Wrong(older, c.Means) == null, "battle-retreat.told-at-start: " + c.What + ": its session is held only after the next battle, in that one's conversation: there it is told of this battle anew, and whether it could retreat and what losing brought with it (" + (older == null ? "no word of the older battle: " + Short(message) : Fine(older, c.Means)) + ")");
                Check(newer != null && (newer.Contains(Heading + "\n") ? Wrong(newer, next.Means) == null : Silent(newer)), "contract, the look back: " + c.What + ": and of the newer battle nothing of the older one's (" + Said(newer ?? "") + ")");
                if (c.Text == "may") Check(Part(older, Ended)?.Contains(Lost) == true && newer != null && !newer.Contains(Lost), "battle-retreat.told-after: and the full retreat stands with the battle it was in, under " + Ended + " (" + Short(Part(older, Ended)) + " / " + Short(Part(newer, Ended)) + ")");
            }
        }

        private const string
            Lost = "Your whole army was on a retreat from 741 s on. The battle was declared lost at 753 s; your men ran on, and nobody came in any more. 160 of them got off the field, 52 fell on the way and 3 were still on it at the end. 1269 never came in.",
            AllIn = "Your whole army was on a retreat from 41 s on. The battle was declared lost at 60 s; your men ran on, and nobody came in any more. 7 of them got off the field, 0 fell on the way and 0 were still on it at the end.",
            Won = "Your whole army was on a retreat from 741 s on. The battle was declared won at 753 s; your men ran on, and nobody came in any more. 160 of them got off the field, 52 fell on the way and 3 were still on it at the end. 1269 never came in.",
            Kept = "Your army is left on the map: 5432 men in 20 parties. 611 of its men are prisoners. Nothing is left of the parties of Rhia and Sevin.",
            Nothing = "Nothing is left of your army on the map. 40 of its men are prisoners. Nothing is left of the party of Rhia.",
            Words_ = "Whatever the module has to say of it, \"in its own words\": 7 % of Mûmak's men, 1,5 km off & away.",
            Left = "Your whole army was on a retreat from 741 s on. The battle was left before it was decided. 160 of them got off the field, 52 fell on the way and 3 were still on it at the end. 1269 never came in.";

        private static void HowItEnded()
        {
            Case storm = Cases()[0], may = Cases().First(c => c.What == "it attacks a siege camp");
            string bare = null;
            foreach ((string what, JToken retreat, bool older) in new (string, JToken, bool)[] { ("no full retreat stood", null, false), ("an older module, which tells nothing of it", null, true) })
            {
                using Talking t = Fought(may);
                string message = LookBack(t, "they won", retreat, older), part = Part(message, Ended);
                Check(part != null && part.Contains("they won") && !Retreat.IsMatch(part) && !Regex.IsMatch(part, @"\bnull\b"), "battle-retreat.told-after: " + what + ": nothing is said of one (" + Short(part) + ")");
                bare ??= part;
                Check(part == bare, "contract, the look back: " + what + ": the part reads the same");
            }
            foreach ((string what, string told, string result) in new[] { ("declared lost during it", Lost, "they won"), ("nobody was still to come", AllIn, "they won"), ("declared won during it", Won, "you won"), ("other words of the module's", Words_, "they won"), ("left before it was decided", Left, "it was left before it was decided"), ("and it is told as its own retreat", Lost, "you retreated") })
            {
                using Talking t = Fought(may);
                string message = LookBack(t, result, told), part = Part(message, Ended);
                Check(part != null && part.Contains(told) && part.Contains(result) && Times(Lines(message), told) == 1, "battle-retreat.told-after: " + what + ": under " + Ended + " it reads word for word what became of its full retreat, once, beside how it ended (" + (part == null ? "no such part" : part.Replace("\n", " / ")) + ")");
                if (result == "they won") Check(part != null && bare != null && bare.Split('\n').All(part.Contains), "contract, the look back: " + what + ": and all that stood there before still does");
            }
            // a retreat made in the open: what is left of the army stands beside it, after it
            Case field = Cases().First(c => c.What == "in the open, it attacks");
            foreach ((string what, string saved) in new[] { ("most of it is left", Kept), ("nothing is", Nothing) })
            {
                using Talking t = Fought(field);
                string message = LookBack(t, "you won", Lost, false, saved), part = Lines(Part(message, Ended));
                int ran = part.IndexOf(Lost, StringComparison.Ordinal), left = part.IndexOf(saved, StringComparison.Ordinal);
                Check(ran >= 0 && left > ran && Times(Lines(message), saved) == 1, "battle-retreat.told-after: a retreat made in the open, " + what + ": under " + Ended + " it reads word for word what of its army is left, once, after what became of the retreat (" + part.Replace("\n", " / ") + ")");
            }
            using (Talking t = Fought(field))
            {
                string part = Lines(Part(LookBack(t, "you won", null), Ended));
                Check(part.Length > 0 && !part.Contains("left on the map") && !Regex.IsMatch(part, @"\bnull\b"), "battle-retreat.told-after: no retreat was made: nothing is said of what is left (" + part.Replace("\n", " / ") + ")");
            }
            using (Talking t = Fought(field))
            {
                Gone(t);
                LookBack(t, "you won", Lost, false, Kept);
                t.Battle = "20260101-120000";
                Fights(t, storm);
                string message = LookBack(t, "they won", null), older = Of1(message, "20260101-100000"), newer = Of1(message, "20260101-120000");
                Check(Part(older, Ended)?.Contains(Kept) == true && newer?.Contains(Kept) == false, "battle-retreat.told-after: its session is held only after the next battle: what was left stands with the battle it was in (" + Short(Part(older, Ended)) + " / " + Short(Part(newer, Ended)) + ")");
            }
            using (Talking t = Fought(may))
            {
                Gone(t);
                LookBack(t, "they won", Lost);
                int had = t.Messages.Count;
                t.Start();
                for (int i = 0; i < 3; i++) t.Settle();
                string message = t.Messages.Skip(had).LastOrDefault(Session);
                Check(Part(message, Ended)?.Contains(Lost) == true, "battle-retreat.told-after: the first look back brought nothing, and the program was started again: it is told once more (" + (message == null ? "no look back" : Short(Part(message, Ended))) + ")");
            }
        }

        // ---------------------------------------------------------------- my lieutenant

        private static void MyLieutenantsText()
        {
            Role mine = Role.For("lieutenant");
            foreach ((string language, string mark) in new[] { ("English", MineEnglish), ("German", MineGerman) })
                Check(Mark(mine.Instructions(language)) == mark, "contract, what it reads: my lieutenant's instructions are word for word what they were, " + language + "." + NewMark + Mark(mine.Instructions(language)));
            string text = mine.Instructions("English");
            Check(Offers(text).Length > 0 && !AnyOfThem.Any(text.Contains), "contract, what it reads: he still has \"retreat\", and nothing of a fight to the end (" + Short(Offers(text).FirstOrDefault()) + ")");
            foreach (Case c in Cases())
            {
                using var t = new Talking("lieutenant");
                t.Ask(A(c, "lieutenant", 1, "opening"));
                Check(Lines(Given(t)) == Lines(text), "contract, what it reads: my lieutenant's text is the same, " + (c.Text == "storm" ? "when I storm" : c.Text == "walls" ? "when my own walls are stormed" : c.What) + " (" + (Given(t) == null ? "none" : Given(t).Length + " characters") + ")");
            }
        }

        // Taken on the same day, like the marks above.
        private const string Messages_ = "259a1c06d6683a003d996da4";

        /// <summary>All he is told in one battle, without the folders, which are others in every run.</summary>
        private static string Told(Case c)
        {
            using var t = new Talking("lieutenant");
            t.Reply = m => "{\"say\": \"yes\", \"note\": \"n\"}";
            t.Ask(A(c, "lieutenant", 1, "opening"));
            t.Ask(A(c, "lieutenant", 2, "words"));
            t.Tokens = 190000;
            t.Ask(A(c, "lieutenant", 3, "words"));
            t.Tokens = 5000;
            t.Ask(A(c, "lieutenant", 4, "words"));   // a new conversation
            LookBack(t, "they won", Lost);
            string all = c.What + "\n" + string.Join("\n=====\n", t.Messages);
            foreach (string folder in new[] { t.Dir, Path.GetDirectoryName(t.Dir), Path.GetDirectoryName(Path.GetDirectoryName(t.Dir)), AppContext.BaseDirectory.TrimEnd('\\') }) all = all.Replace(folder, "<folder>").Replace(folder.Replace('\\', '/'), "<folder>");
            return all;
        }

        private static void MyLieutenantsMessages()
        {
            var all = new List<string>();
            foreach (Case c in Cases())
            {
                string told = Told(c);
                all.Add(told);
                int messages = Regex.Matches(told, "\n=====\n").Count + 1;
                Check(messages == 4 && !AnyOfThem.Any(told.Contains) && !Retreat.IsMatch(told), "contract, what it reads: " + c.What + ": my lieutenant is told nothing of a retreat, of losing, or of a look back (" + messages + " messages; " + Said(told) + ")");
            }
            Check(all.Count > 0 && Told(Cases()[0]) == all[0], "contract: his messages are the same when the same battle is told again, so that they can be held against a mark");
            Check(Mark(string.Join("\n#####\n", all)) == Messages_, "contract, what it reads: all my lieutenant is told in " + all.Count + " kinds of battle is word for word what it was." + NewMark + Mark(string.Join("\n#####\n", all)));
        }

        // ---------------------------------------------------------------- the checks notice it

        /// <summary>Made-up messages and texts: the right one passes, each wrong one is noticed.</summary>
        private static void TheyNotice()
        {
            foreach (Case c in Cases().Where(c => c.Looks))
            {
                string Message(string line) => "WAKE 1\n\n" + Heading + "\nA battle of the made-up kind.\n" + (line == null ? "" : line + "\n") + "Your army: 100 men.\n\nTHE GROUND\nflat\n";
                Check(Wrong(Message(c.Means), c.Means) == null, "contract: a message with the right sentences passes, " + c.What);
                string[] bad =
                {
                    Message(null), Message(c.Means.Replace("your", "the")), Message("It is dark. " + c.Means), Message(c.Means + " Think of it."), Message(c.Means + "\n" + c.Means), Message(null) + "\n" + c.Means + "\n", Message(c.Means) + "\n" + c.Means,
                    Message(Cases().First(o => o.Means != c.Means).Means)
                };
                Check(bad.All(m => Wrong(m, c.Means) != null), "contract: and none without them, with another word, with more on the same line, twice, in another part or with another battle's, " + c.What + " (" + bad.Count(m => Wrong(m, c.Means) == null) + " got through)");
            }
            // a text made of the one that offers a retreat
            string plain = Room.Instructions("English"), garrison = Text("English", true);
            string end = Under(plain, l => TheEnd.IsMatch(l));
            string[] lines = Lines(plain).Split('\n');
            string Without(string l) => string.Join(" ", Sentences(l).Where(s => !Retreat.IsMatch(s) || s == OfTheWord));
            string Made(string line, string under)
            {
                var made = new List<string>();
                string head = null;
                foreach (string l in lines)
                {
                    if (l.StartsWith("#")) { head = l.TrimStart('#', ' ').Trim(); made.Add(l); if (head == under && line != null) made.Add(line); continue; }
                    if (!Retreat.IsMatch(l)) { made.Add(l); continue; }
                    string left = Without(l);
                    if (left.Length > 0) made.Add(left);
                }
                return string.Join("\n", made);
            }
            string right = Made(Line_, end);
            List<string> none = Faults(right, plain, garrison);
            Check(none.Count == 0, "contract: a made-up text for a fight to the death passes, the line under \"" + end + "\" (" + Words(none) + ")");
            string other = lines.Where(l => l.StartsWith("#")).Select(l => l.TrimStart('#', ' ').Trim()).FirstOrDefault(h => h != end), one = Sentences(right).First(s => s.Length > 60 && !Around.IsMatch(s));
            foreach ((string what, string text) in new[]
            {
                ("the one that offers a retreat", plain), ("the garrison's", garrison), ("one without the line", Made(null, end)), ("one with another word in the line", Made(Line_.Replace("isn't given", "is not given"), end)), ("one with the line in another part", Made(Line_, other)),
                ("one that lost a sentence", right.Replace(one, "")), ("one that offers it once", right + "\n- {\"do\": \"retreat\"} takes them off the field"), ("one that speaks of a garrison", right + "\n- A garrison stands to the last man."), ("one with a gap", right + "\n{{more to come}} new men"), ("none", null)
            })
                Check(Faults(text, plain, garrison).Count > 0, "contract: but not " + what + " (" + Words(Faults(text, plain, garrison).Take(2)) + ")");
            Check(Mark("a\r\nb") == Mark("a\nb") && Mark("a b") != Mark("a  b") && Mark("a b") != Mark("a c"), "contract: a mark changes with any word, and not with the line's end");
        }

        private static void Check(bool ok, string what) => Program.Check(ok, what);
    }
}
