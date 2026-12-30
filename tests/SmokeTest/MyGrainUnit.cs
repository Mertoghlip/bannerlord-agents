using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using BannerlordAgents;
using Newtonsoft.Json.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.Core;
using TaleWorlds.Library;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// Grain from my own inventory (unit my-grain, Dec 30): sent by my own hand in three questions, or by my lieutenant on my word. Written from the entries lieutenant.grain-* and grain.*, the
        /// gold rules they point to and the contract my-grain alone. What matters most: nothing leaves my inventory before my yes, nothing leaves it on words I didn't type, no lord gets it twice, and
        /// not a sack comes from nothing or is lost. Walked on the game's own heroes, parties, inventories and question boxes, in a domain of its own that finds the game's DLLs (GrainWorld).
        /// </summary>
        private static void MyGrainTests(string root, string[] only = null)
        {
            AppDomain own = AppDomain.CreateDomain("my own grain", null, AppDomain.CurrentDomain.SetupInformation);
            try
            {
                var bench = (MyGrainBench)own.CreateInstanceAndUnwrap(typeof(MyGrainBench).Assembly.FullName, typeof(MyGrainBench).FullName);
                foreach (string line in bench.Run(Path.Combine(root, "my-grain"), only ?? new string[0]))
                    if (line[0] == ' ') Console.WriteLine(line); else Check(line[0] == '+', line.Substring(1));
            }
            finally { AppDomain.Unload(own); }
        }

        /// <summary>"SmokeTest --my-grain [words]": these checks alone; with words, only the parts whose name holds one of them.</summary>
        private static int MyGrainAlone(string[] args)
        {
            string root = Path.Combine(Path.GetTempPath(), "BannerlordAgents-smoketest-mygrain");
            try { Directory.Delete(root, true); } catch { /* first run */ }
            Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", root);
            return MyGrainAloneRun(root, args.Skip(1).ToArray());   // a separate method, so nothing of the module is touched before the folder is set
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static int MyGrainAloneRun(string root, string[] only)
        {
            Check(Paths.Root == root, "the test writes to its own folder, never the game's (" + Paths.Root + ")");
            Diag.StartLaunch();
            Settings.Notify = false;
            Settings.AgentDir = Path.Combine(root, "agent");
            MyGrainTests(root, only);
            Console.WriteLine(_failures == 0 ? "\nALL OF THESE CHECKS PASSED" : "\n" + _failures + " CHECK(S) FAILED");
            return _failures == 0 ? 0 : 1;
        }
    }

    /// <summary>My own grain in a domain that has the game's DLLs. Each line it returns is a check: "+" or "-", then its words; a blank first: a note.</summary>
    internal sealed class MyGrainBench : MarshalByRefObject
    {
        public override object InitializeLifetimeService() => null;
        public string[] Run(string dir, string[] only) { InstalledGame.Find(); return Checks(dir, only); }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static string[] Checks(string dir, string[] only)
        {
            var lines = new List<string>();
            try { new MyGrainUnit(dir, (ok, what) => lines.Add((ok ? "+" : "-") + what.Replace("\r\n", " | ").Replace("\n", " | ")), lines.Add) { Only = only }.Run(); }
            catch (Exception e) { lines.Add("-contract: my own grain could be tried on the game's own types: " + e.ToString().Replace("\r\n", " | ")); }
            return lines.ToArray();
        }
    }

    /// <summary>What these checks need beside GrainWorld: the game's question boxes, heard and answered; my typed words and my lieutenant's answers to them, one by one; what my message log says.</summary>
    internal abstract class MyGrainWorld : GrainWorld
    {
        protected MyGrainWorld(string dir, Action<bool, string> check) : base(dir, check)
        {
            MBInformationManager.OnShowMultiSelectionInquiry += (data, pause, first) => Boxes.Add(new Box { Whom = data, Pause = pause });
            InformationManager.OnShowTextInquiry += (data, pause, first) => Boxes.Add(new Box { HowMuch = data, Pause = pause });
            InformationManager.OnShowInquiry += (data, pause, first) => Boxes.Add(new Box { Ask = data, Pause = pause });
        }

        // ---------- the game's boxes ----------

        /// <summary>One box the game was asked to show.</summary>
        internal sealed class Box
        {
            public MultiSelectionInquiryData Whom;
            public TextInquiryData HowMuch;
            public InquiryData Ask;
            public bool Pause;
            /// <summary>It only tells me something: one button.</summary>
            public bool Tells => Ask != null && Ask.IsAffirmativeOptionShown != Ask.IsNegativeOptionShown;
            public bool Sure => Ask != null && !Tells;
            /// <summary>A button to stop is shown (the list's is, in the game, where IsExitShown is true).</summary>
            public bool CanStop => Whom != null ? Whom.IsExitShown : HowMuch != null ? HowMuch.IsNegativeOptionShown : Ask.IsNegativeOptionShown;
            public string Text => Whom != null ? Whom.DescriptionText : HowMuch != null ? HowMuch.Text : Ask.Text;
            public string Kind => Whom != null ? "the list" : HowMuch != null ? "how much" : Tells ? "a word to me" : "am I sure";
            public override string ToString() => Kind + ": " + Text;
        }

        protected readonly List<Box> Boxes = new List<Box>();
        private int _seen;
        /// <summary>More than one box came at once, somewhere.</summary>
        protected bool TwoAtOnce;

        /// <summary>The box that has come since I last looked (null: none); the game's clock stands still meanwhile.</summary>
        protected Box Next()
        {
            Quiet();
            if (Boxes.Count > _seen + 1) TwoAtOnce = true;
            Box b = Boxes.Count > _seen ? Boxes[Boxes.Count - 1] : null;
            _seen = Boxes.Count;
            return b;
        }

        protected Box Opens() { Next(); GrainHand.Open(); return Next(); }
        protected static InquiryElement In(Box list, Hero h) => list.Whom.InquiryElements.FirstOrDefault(e => e.Identifier as string == h.StringId);
        // where the box isn't there, the next one doesn't come either, and the check that looks for it says so
        protected Box Chooses(Box list, Hero h) { if (list?.Whom == null || In(list, h) == null) return null; list.Whom.AffirmativeAction(new List<InquiryElement> { In(list, h) }); return Next(); }
        protected Box Types(Box b, string typed) { if (b?.HowMuch == null) return null; b.HowMuch.AffirmativeAction(typed); return Next(); }
        /// <summary>I press yes, or the one button there is.</summary>
        protected Box Presses(Box b)
        {
            if (b?.Ask == null) return null;
            if (b.Ask.IsAffirmativeOptionShown) b.Ask.AffirmativeAction?.Invoke(); else b.Ask.NegativeAction?.Invoke();
            return Next();
        }
        protected Box Stops(Box b)
        {
            if (b == null) return null;
            if (b.Whom != null) b.Whom.NegativeAction?.Invoke(new List<InquiryElement>()); else if (b.HowMuch != null) b.HowMuch.NegativeAction?.Invoke(); else b.Ask.NegativeAction?.Invoke();
            return Next();
        }
        /// <summary>The way to the last question.</summary>
        protected Box ToTheLast(Hero h, string typed) => Types(Chooses(Opens(), h), typed);
        protected static string Shown(Box b) => b == null ? "no box" : b.ToString();

        // ---------- the world ----------

        /// <summary>A new campaign, and a game loaded in it: my lieutenant serves, my grain and everybody's is set.</summary>
        protected void Game(int mine = 100, int others = 100)
        {
            Anew();
            Load();
            Answers();
            foreach (Hero h in Everyone) if (h.PartyBelongedTo?.LeaderHero == h) SetGrain(h, h == Me ? mine : others);
            Read();
            Next();
        }

        /// <summary>My lieutenant's part takes the orders for my grain from the start of the game on. If a load alone didn't get it there, I put it there, so that the rest can still be checked.</summary>
        private void Answers()
        {
            if (GrainOrder.ForRuler != null) return;
            _check(false, "contract, my lieutenant's order: GrainOrder.ForRuler is filled once a game is loaded");
            FieldInfo there = Field(typeof(GrainOrder), "ForRuler");
            foreach (MethodInfo m in typeof(LieutenantGrain).GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                if (Delegate.CreateDelegate(there.FieldType, m, false) is Delegate d) { there.SetValue(null, d); return; }
        }

        protected static void Men(Hero h, int men) => Put(h.PartyBelongedTo.Party.MemberRoster, "_totalRegulars", men);
        protected static int AllFood(Hero h) => Bags(h).GetItemNumber(DefaultItems.Grain) + h.PartyBelongedTo.Party.ItemRoster.Where(e => e.EquipmentElement.Item != DefaultItems.Grain).Sum(e => e.EquipmentElement.Item.StringId == "sheep" ? 2 * e.Amount : e.Amount);

        /// <summary>What I have and what is under way: what must not change while nothing is sent.</summary>
        protected string Stand => Grain(Me) + " with me, " + Everything + " in all, " + ShownAll;

        // ---------- my words and my lieutenant's answers ----------

        /// <summary>The number of my last message; never one that has been used, whatever the game was that is left.</summary>
        protected int LastWords = 1000;

        protected int Typed() { Lieutenant.Sent(++LastWords); return LastWords; }
        protected int FromAFile() { Lieutenant.Sent(++LastWords, true); return LastWords; }
        /// <summary>I type words, and they are answered at once with these orders; the clock stands still.</summary>
        protected int Told_(params string[] orders) { int n = Typed(); Answer(n, Gives(orders)); return n; }
        /// <summary>The same, and then the clock runs.</summary>
        protected int Done(params string[] orders) { int n = Told_(orders); Clock(); return n; }

        /// <summary>The message as the game writes it for my words (chat.json).</summary>
        protected JObject Message(string words, bool fromFile = false, bool inBattle = false)
        {
            Letter();
            Put(null, "_next", ++LastWords, typeof(Lieutenant));
            Lieutenant.OnPlayerSays(words, fromFile, inBattle);
            JObject chat = Letter();
            if (chat == null || Number(chat) != LastWords) _check(false, "contract, chat.json: my words reach my lieutenant (" + Seen(chat) + ")");
            return chat;
        }
        /// <summary>A message that nobody's words began: its watches or a refused order (null: none).</summary>
        protected JObject Wake()
        {
            JObject chat = Letter();
            if (chat != null) LastWords = Math.Max(LastWords, Number(chat));
            return chat;
        }

        protected static string Order(string target, int amount, string more = "", string from = "ruler") => Raw(target, amount.ToString(CultureInfo.InvariantCulture), more, from);
        protected static string Raw(string target, string amount, string more = "", string from = "ruler")
            => "{\"do\": \"grain\", \"lord\": \"" + from + "\", \"target\": \"" + target + "\"" + (amount == null ? "" : ", \"amount\": " + amount) + more + "}";
        protected static string Keeps(double days) => ", \"keep_days\": " + days.ToString(CultureInfo.InvariantCulture);
        /// <summary>An order beside it that is no business of my grain's: gold from one lord of mine to another.</summary>
        protected static string Beside(int amount = 7) => Gift("lord_hired", "lord_cousin", amount);
        protected void Purses() { Hired.Gold = 500000; Cousin.Gold = 0; }

        protected static bool Refused(string receipt) => receipt.Contains(": REFUSED.");
        /// <summary>What went out of my inventory by my lieutenant and is on its way.</summary>
        protected static int To(Hero h) => Loads.Where(l => l.Lord == h.StringId && l.Mine && !l.Back).Sum(l => l.Amount);

        // ---------- what I read ----------

        /// <summary>What my message log has got since I last looked, without what my lieutenant says in its answers.</summary>
        protected List<string> Read()
        {
            Quiet();
            List<string> l = Log.Where(x => !x.Contains("As you say.")).ToList();
            Log.Clear();
            return l;
        }

        private static List<KeyValuePair<string, uint>> Window => ((System.Collections.IList)Field(typeof(LieutenantWindow), "Lines").GetValue(null)).Cast<KeyValuePair<string, uint>>().ToList();
        /// <summary>What stands in my lieutenant's window that is neither my words nor its answers.</summary>
        protected static List<string> InTheWindow => Window.Select(l => l.Key).Where(l => !l.StartsWith("You: ", StringComparison.Ordinal) && !l.StartsWith("Lieutenant: ", StringComparison.Ordinal)).ToList();

        // ---------- words ----------

        protected static bool None(string s) => string.IsNullOrWhiteSpace(s);
        protected static string Joined(IEnumerable<string> lines) => string.Join(" / ", lines);

        /// <summary>The numbers of a text, each as it is written, 1,000 as 1000.</summary>
        protected static List<double> Numbers(string text)
            => Regex.Matches(Regex.Replace(text ?? "", @"(?<=\d)[,.'\u00A0 ](?=\d{3}(?!\d))", ""), @"(?<![\d.])\d+(\.\d+)?").Cast<Match>().Select(m => double.Parse(m.Value, CultureInfo.InvariantCulture)).ToList();
        /// <summary>Does it say so many days, to the tenth or to the day, rounded down or to the nearest?</summary>
        protected static bool SaysDays(string text, double days) => Numbers(text).Any(x => (x <= days + 0.051 && x >= days - 0.1001) || Near(x, Math.Round(days)) || Near(x, Math.Floor(days)));
        /// <summary>A number that is none: what comes out when "for ever" or "no way" is written as one.</summary>
        protected static bool Odd(string text) => text != null && Regex.IsMatch(text, @"NaN|∞|Infinity|2,?147,?483,?64[78]|\dE[+-]?\d", RegexOptions.IgnoreCase);
        /// <summary>A text with its numbers and dates taken out and one day written as two are, so that two of them can be held against each other.</summary>
        protected static string Bare(string text)
        {
            string t = Regex.Replace((text ?? "").ToLowerInvariant(), @"(spring|summer|autumn|winter|fall) \d+(, \d+)?(, \d\d:\d\d)?", "#");
            t = Regex.Replace(t, @"\d+([.,]\d+)*", "#");
            t = Regex.Replace(t, @"\b(day|hour|sack|bag|load|unit|man|piece)s\b", "$1");
            return Regex.Replace(t, @"\s+", " ").Trim();
        }
        protected static bool Speaks(string text, string pattern) => text != null && Regex.IsMatch(text, pattern, RegexOptions.IgnoreCase);
        // what a reason speaks of, in whatever words: the entries name the fact, not the wording
        protected const string OfASiege = "besieg|siege|shut in|surround|encircl", OfPrison = "prison|captiv|captur|taken|in chains", OfNoParty = "part(y|ies)|leads (no|nobody)", OfDeath = "dead|died|dies|death|killed|fell|fallen|alive|living|no longer lives",
                               OfAnotherRealm = "realm|kingdom|Arnor|Mordor|serve|side|belong", OfNoWay = "way|road|path|route|reach", OfMyInventory = "inventor|trad|barter", OfNoGrain = "grain|none|nothing", OfNobody = "lord|nobody|no one|anybody|anyone|whom|part(y|ies)|alone";
        /// <summary>Does it say that there is none: as a zero, or in words?</summary>
        protected static bool SaysNone(string text) => Has(text, 0) || Speaks(text, @"\b(no|not|none|nothing|without|empty|nobody|never)\b|n't\b");
        /// <summary>Does this reason stand in the text? It may begin with a capital there and end with a full stop, or go on.</summary>
        protected static bool Holds(string text, string reason) => !None(reason) && Core(text).Contains(Core(reason));
        private static string Core(string text) => Regex.Replace(text ?? "", @"\s+", " ").Trim().TrimEnd('.', '!', ' ').ToLowerInvariant();
    }

    internal sealed class MyGrainUnit : MyGrainWorld
    {
        public string[] Only = new string[0];
        private readonly Action<string> _note;
        public MyGrainUnit(string dir, Action<bool, string> check, Action<string> note) : base(dir, check) { _note = note; }

        public void Run()
        {
            Background.Start();
            foreach (var part in new (string Name, Action Do)[]
            {
                ("the list", TheList), ("the list's order", TheListsOrder), ("lords who can't be chosen", Barred), ("no list", NoList), ("nobody to send it to", NobodyThere), ("the search field", TheSearchField), ("three questions", ThreeQuestions), ("stopping", Stopping),
                ("the button", TheButton), ("before I type", BeforeITyped), ("typed", TypedIn), ("the last question", TheLastQuestion), ("my own food", MyOwnFood), ("no way", NoWayByHand), ("yes too late", YesTooLate),
                ("yes twice", YesTwice), ("by hand, by chance", ByHandByChance),
                ("an order", AnOrder), ("words I didn't type", NotTyped), ("woken", Woken), ("given once", Once), ("an answer I hadn't read", Unread), ("an answer too late", LateAnswer), ("a change", AChange),
                ("a change too late", ChangeTooLate), ("on its way", OnceOnItsWay), ("after a save", AfterASave), ("weighed together", Together), ("days kept", DaysKept), ("fails alone", FailsAlone),
                ("while it waits", WhileItWaits), ("a name", AName), ("what comes after", WhatComesAfter), ("not out of its answer", NotOutOfItsAnswer), ("odd amounts", OddAmounts), ("shadow", InShadow),
                ("a proposal", AProposal), ("what it reads", WhatItReads), ("every message", EveryMessage), ("told", ToldInTheLog), ("the full hour", TheFullHour), ("a load", ALoadBetween), ("by chance", ByChance)
            })
            {
                if (Only.Length > 0 && !Only.Any(part.Name.Contains)) continue;
                var clock = Stopwatch.StartNew();
                Settings.LieutenantRefusals = false;   // it is woken by refused orders only where that is what is looked at
                Settings.AgentDir = Path.Combine(_dir, "channel");
                try { Game(); part.Do(); }
                catch (Exception e) { _check(false, "contract: " + part.Name + " could be walked to its end: " + e); }
                _note("  (" + part.Name + ": " + clock.ElapsedMilliseconds + " ms)");
            }
            Settings.LieutenantRefusals = true;
        }

        // ==================== by my own hand ====================

        private static string Row(GrainRow r) => r == null ? "no row" : r.Line + (r.Bar == null ? "" : " [" + r.Bar + "]");
        private static string Rows(IEnumerable<GrainRow> rows) => Joined(rows.Select(Row));
        private static GrainRow Of(List<GrainRow> rows, Hero h) => rows.FirstOrDefault(r => r.Lord == h);

        /// <summary>His food lasts so many days at 10 a day; what he had is gone.</summary>
        private static void Lasts(Hero h, int days) => SetFood(h, DefaultItems.Grain, days * 10);

        private void TheList()
        {
            Game(500);
            Way = (a, b) => 60;
            Send(Me, Brand, 13);
            Send(Girion, Brand, 9);
            Lasts(Girion, 12); Lasts(Son, 3); Lasts(Brand, 7); Lasts(Hired, 41); Lasts(Cousin, 19);
            Men(Girion, 211); Men(Son, 87); Men(Brand, 143); Men(Hired, 62); Men(Cousin, 98);
            List<GrainRow> rows = GrainHand.Lords();
            _check(rows.Select(r => r.Lord).OrderBy(h => h.StringId, StringComparer.Ordinal).SequenceEqual(new[] { Brand, Cousin, Girion, Hired, Son }.OrderBy(h => h.StringId, StringComparer.Ordinal)),
                   "lieutenant.grain-lords: every lord of my realm who leads a party stands in the list once, those of my own clan and those hired for pay too; not I, not one who rides with me, not one at home, nobody of another realm (" + Rows(rows) + ")");
            _check(rows.Select(r => r.Lord).SequenceEqual(new[] { Son, Brand, Girion, Cousin, Hired }), "lieutenant.grain-lords: he whose food ends first is at the top: 3, 7, 12, 19 and 41 days (" + Rows(rows) + ")");
            foreach (var (h, name, men, days) in new[] { (Son, "Bain", 87, 3), (Brand, "Brand", 143, 7), (Girion, "Girion", 211, 12), (Cousin, "Halbarad", 98, 19), (Hired, "Dernhelm", 62, 41) })
            {
                string line = Of(rows, h)?.Line;
                _check(line != null && line.Contains(name) && Has(line, men) && SaysDays(line, days), "lieutenant.grain-lords: his line names him and says how many men he has and how many days his food lasts, " + men + " and " + days + " (" + line + ")");
            }
            _check(Has(Of(rows, Brand)?.Line, 22), "lieutenant.grain-lords: and how much grain is on its way to him, 13 of mine and 9 of Girion's (" + Of(rows, Brand)?.Line + ")");
            _check(rows.All(r => r.Bar == null), "contract, Lords: no reason stands with those who can be chosen (" + Rows(rows) + ")");
            // the same, in the box
            Box box = Opens();
            _check(box?.Whom != null, "lieutenant.grain-button: the first question is to whom (" + Shown(box) + ")");
            _check(box.Whom.InquiryElements.Select(e => e.Identifier as string).SequenceEqual(rows.Select(r => r.Lord.StringId)) && box.Whom.InquiryElements.Select(e => e.Title).SequenceEqual(rows.Select(r => r.Line)) && box.Whom.InquiryElements.All(e => e.IsEnabled),
                   "contract, the first box: one element a lord, by his id, with his line, in the list's order, and all of these can be chosen (" + Joined(box.Whom.InquiryElements.Select(e => e.Identifier + " " + e.Title + (e.IsEnabled ? "" : " (off)"))) + ")");
            _check(box.Whom.MaxSelectableOptionCount == 1 && box.Whom.MinSelectableOptionCount == 1, "contract, the first box: exactly one is chosen (" + box.Whom.MinSelectableOptionCount + " to " + box.Whom.MaxSelectableOptionCount + ")");
            // who comes and goes
            Captured(Girion);
            Dies(Cousin);
            Joins(Hired.Clan, Mordor);
            Joins(Gothmog.Clan, My);
            rows = GrainHand.Lords();
            _check(rows.Select(r => r.Lord).OrderBy(h => h.StringId, StringComparer.Ordinal).SequenceEqual(new[] { Brand, Gothmog, Son, Ufthak }.OrderBy(h => h.StringId, StringComparer.Ordinal)),
                   "lieutenant.grain-lords: one taken prisoner, one dead and one gone over to another realm are off the list, two who came over to mine are on it (" + Rows(rows) + ")");
            // grain that turned round isn't on its way to him any more
            Game(500);
            Way = (a, b) => 60;
            Send(Me, Brand, 4321);
            Send(Me, Brand, 433);
            Enters(Brand, Castle); Besieged.Add(Castle);
            Until(Start + 25);
            _check(Loads.Count == 1 && Loads[0].Back && (!Has(Of(GrainHand.Lords(), Brand)?.Line, 433) || Speaks(Of(GrainHand.Lords(), Brand).Line, "turn|back")), "lieutenant.grain-lords: grain that turned round isn't on its way to him any more (" + ShownAll + "; " + Row(Of(GrainHand.Lords(), Brand)) + ")");
        }

        private void TheListsOrder()
        {
            Game(500, 0);
            // many mouths empty much food sooner
            SetGrain(Girion, 100); SetGrain(Son, 900); Eats[Son] = 180; SetGrain(Brand, 60); SetGrain(Hired, 80); SetGrain(Cousin, 10); SetFood(Cousin, Fish, 60); SetFood(Cousin, Sheep, 10);
            List<GrainRow> rows = GrainHand.Lords();
            _check(rows.Select(r => r.Lord).SequenceEqual(new[] { Son, Brand, Hired, Cousin, Girion }), "lieutenant.grain-lords: it goes by the days, not by the sacks, and all his food counts: 5 days of 900 for 180 a day, 6, 8, 9 (10 grain, 60 fish and 10 sheep) and 10 (" + Rows(rows) + ")");
            // one who eats nothing, one who has nothing, one who has nothing and needs nothing
            Eats[Son] = 0; SetGrain(Son, 1); SetGrain(Brand, 0);
            rows = GrainHand.Lords();
            _check(rows.First().Lord == Brand && rows.Last().Lord == Son, "lieutenant.grain-lords: one without food is at the top, one who eats nothing at the bottom, for his never ends (" + Rows(rows) + ")");
            _check(rows.All(r => !Odd(r.Line)), "lieutenant.grain-lords: and no line has a number that is none (" + Rows(rows) + ")");
            SetGrain(Son, 0);
            rows = GrainHand.Lords();
            _check(rows.Count == 5 && rows.All(r => !Odd(r.Line)) && rows.Where(r => r.Lord != Son).Select(r => r.Lord).SequenceEqual(new[] { Brand, Hired, Cousin, Girion }), "lieutenant.grain-lords: one who has nothing and eats nothing doesn't upset the order of the others (" + Rows(rows) + ")");
            // two alike
            Eats.Clear();
            Lasts(Girion, 5); Lasts(Son, 9); Lasts(Brand, 5); Lasts(Hired, 2); SetFood(Cousin, Fish, 0); SetFood(Cousin, Sheep, 0); Lasts(Cousin, 9);
            rows = GrainHand.Lords();
            _check(rows.Count == 5 && rows[0].Lord == Hired && new HashSet<Hero> { rows[1].Lord, rows[2].Lord }.SetEquals(new[] { Girion, Brand }) && new HashSet<Hero> { rows[3].Lord, rows[4].Lord }.SetEquals(new[] { Son, Cousin }),
                   "lieutenant.grain-lords: lords whose food lasts equally long all stand there, between those with less and those with more (" + Rows(rows) + ")");
            // by chance
            var r = new Random(61);
            string wrong = null;
            Hero[] five = { Girion, Son, Brand, Hired, Cousin };
            for (int i = 0; i < 150 && wrong == null; i++)
            {
                foreach (Hero h in five)
                {
                    SetGrain(h, r.Next(4) == 0 ? r.Next(0, 5) : r.Next(0, 700));
                    SetFood(h, Fish, r.Next(3) == 0 ? r.Next(0, 90) : 0);
                    SetFood(h, Sheep, r.Next(5) == 0 ? r.Next(0, 30) : 0);
                    Eats[h] = r.Next(12) == 0 ? 0 : r.Next(1, 90) / 2.0;
                    Men(h, r.Next(1, 900));
                }
                double Days(Hero h) => Eats[h] <= 0 ? double.PositiveInfinity : AllFood(h) / Eats[h];
                rows = GrainHand.Lords();
                string all = Rows(rows) + "; by the rules " + Joined(five.OrderBy(Days).Select(h => h.StringId + " " + Days(h).ToString("0.##", CultureInfo.InvariantCulture)));
                if (rows.Count != 5 || rows.Select(x => x.Lord).Distinct().Count() != 5) wrong = "not all five: " + all;
                for (int k = 1; k < rows.Count && wrong == null; k++) if (Days(rows[k - 1].Lord) > Days(rows[k].Lord) + 1e-3) wrong = all;
                foreach (GrainRow x in rows)
                    if (wrong == null && (Odd(x.Line) || !Has(x.Line, x.Lord.PartyBelongedTo.Party.MemberRoster.TotalManCount) || (Days(x.Lord) >= 1 && Eats[x.Lord] > 0 && !SaysDays(x.Line, Days(x.Lord))))) wrong = "his line: " + x.Line + "; " + all;
            }
            _check(wrong == null, "lieutenant.grain-lords: 150 realms made by chance: always all of them, by their days, each with his men and his days (" + (wrong ?? "all right") + ")");
        }

        private void Barred()
        {
            foreach (var (what, place) in new[] { ("castle", Castle), ("town", Town) })
            {
                Game(500);
                Lasts(Girion, 2); Lasts(Son, 3); Lasts(Brand, 7);
                Enters(Girion, place); Besieged.Add(place);
                List<GrainRow> rows = GrainHand.Lords();
                GrainRow row = Of(rows, Girion);
                _check(row != null && !None(row.Bar) && Speaks(row.Bar, OfASiege), "lieutenant.grain-lord-barred: one inside a besieged " + what + " stands in the list with the reason (" + Rows(rows) + ")");
                _check(rows[0].Lord == Girion, "lieutenant.grain-lords: he stands where his food puts him, at the top (" + Rows(rows) + ")");
                Box box = Opens();
                InquiryElement his = In(box, Girion);
                _check(row != null && his != null && !his.IsEnabled && Holds(his.Hint, row.Bar), "lieutenant.grain-lord-barred: he can't be chosen, and the reason is what I read of it (" + his?.Hint + ")");
                _check(box.Whom.InquiryElements.Where(e => e != his).All(e => e.IsEnabled) && box.Whom.InquiryElements.Count == 5, "lieutenant.grain-lord-barred: all others can (" + Joined(box.Whom.InquiryElements.Select(e => e.Title + (e.IsEnabled ? "" : " (off)"))) + ")");
                Besieged.Clear();
                _check(Of(GrainHand.Lords(), Girion).Bar == null && In(Opens(), Girion).IsEnabled, "lieutenant.grain-lord-barred: once the siege is over he can be chosen again");
            }
            Game(500);
            Room[Brand] = -100;
            Enters(Son, Town);
            Besieged.Add(Theirs);
            Camps(Girion, Theirs);
            Enters(Hired, Village);
            _check(GrainHand.Lords().All(r => r.Bar == null), "lieutenant.grain-lord-barred: one who can carry no more, one in a town nobody besieges, one in a siege camp and one in a village can be chosen (" + Rows(GrainHand.Lords()) + ")");
            // his party still goes by his name for a moment
            Put(Cousin, "_heroState", Hero.CharacterStates.Prisoner);
            GrainRow taken = Of(GrainHand.Lords(), Cousin);
            _check(taken == null || !None(taken.Bar), "lieutenant.grain-lord-barred: a prisoner can't be chosen, though a party still goes by his name (" + Row(taken) + ")");
            // all of them
            Game(500);
            foreach (Hero h in new[] { Girion, Son, Brand, Hired, Cousin }) Enters(h, Castle);
            Besieged.Add(Castle);
            Box none = Opens();
            _check(none?.Whom != null && none.Whom.InquiryElements.Count == 5 && none.Whom.InquiryElements.All(e => !e.IsEnabled && !None(e.Hint)), "lieutenant.grain-no-list: the lords are shown when none of them can be sent any, for they lead parties: each stands there with his reason (" + Shown(none) + ")");
            WaysAsked.Clear();
            GrainHand.Lords();
            _check(WaysAsked.Count == 0, "contract, grain-gifts Bar: the list asks for no way, which takes the game long (" + WaysAsked.Count + ")");
        }

        private void NoList()
        {
            var why = new List<string>();
            foreach (var (what, befalls, ends, speaks) in new (string, Action, Action, string)[]
            {
                ("I have none", () => SetGrain(Me, 0), () => SetGrain(Me, 1), OfNoGrain),
                ("I am a prisoner", () => Captured(Me), () => Freed(Me), OfPrison),
                ("I am inside a besieged castle", () => { Enters(Me, Castle); Besieged.Add(Castle); }, () => Besieged.Clear(), OfASiege),
                ("I have an inventory open", () => InventoryOpen = true, () => InventoryOpen = false, OfMyInventory),
                ("I serve no realm", () => Joins(Me.Clan, null), () => Joins(Me.Clan, My), OfAnotherRealm + "|" + OfNobody),
                ("I am inside a besieged town", () => { Enters(Me, Town); Besieged.Add(Town); }, () => Leaves(Me), OfASiege),
                ("I have other food but no grain", () => { SetGrain(Me, 0); SetFood(Me, Fish, 300); }, () => SetGrain(Me, 1), OfNoGrain),
                ("my party is gone", () => LosesParty(Me), () => Freed(Me), OfNoParty)
            })
            {
                Game();
                bool could = GrainHand.Bar() == null;
                befalls();
                string bar = GrainHand.Bar(), stand = Stand;
                Box box = Opens();
                _check(could && Speaks(bar, speaks) && box != null && box.Tells && Holds(box.Text, bar), "lieutenant.grain-no-list: " + what + ": the button says why, in a box with one button, and shows no lords (" + (bar ?? "no reason") + "; " + Shown(box) + ")");
                why.Add(Reason(bar));
                _check(box == null || !box.Tells || (Presses(box) == null && Stand == stand), "lieutenant.grain-no-list: " + what + ": I press the button, and nothing more comes");
                ends();
                _check(GrainHand.Bar() == null && Opens()?.Whom != null, "lieutenant.grain-no-list: " + what + " no longer: the lords are shown again (" + (GrainHand.Bar() ?? "no reason") + ")");
            }
            _check(why.Take(5).Distinct().Count() == 5, "lieutenant.grain-no-list: no grain, a prisoner, a besieged place, an open inventory and no realm are five different reasons (" + Joined(why.Take(5)) + ")");
            Game(1);
            Eats[Me] = 400;
            _check(GrainHand.Bar() == null && Opens()?.Whom != null, "lieutenant.grain-my-own-food: one last sack, and my men eat 400 a day: I can still send it by my own hand (" + (GrainHand.Bar() ?? "no reason") + ")");
            Game();
            Enters(Me, Town);
            string town = GrainHand.Bar();
            Leaves(Me);
            Besieged.Add(Theirs);
            Camps(Me, Theirs);
            _check(town == null && GrainHand.Bar() == null, "grain.not-out-of-a-siege: in a town nobody besieges I can, and in the siege camp before a castle (" + (town ?? GrainHand.Bar() ?? "no reason") + ")");
        }

        /// <summary>No other lord of my realm leads a party: then there is no list either.</summary>
        private void NobodyThere()
        {
            Hero[] Five() => new[] { Girion, Son, Brand, Hired, Cousin };
            string full;
            SetGrain(Me, 0);
            full = Bare(GrainHand.Bar());
            foreach (var (what, befalls) in new (string, Action)[]
            {
                ("all of them are prisoners", () => { foreach (Hero h in Five()) Captured(h); }),
                ("all of them are without a party", () => { foreach (Hero h in Five()) LosesParty(h); }),
                ("I am alone in my realm but for one who rides with me", () => { foreach (Hero h in new[] { Girion, Brand, Hired }) Joins(h.Clan, Mordor); Dies(Cousin); }),
                ("all of them are dead, and one is left who sits at home", () => { foreach (Hero h in Five()) Dies(h); })
            })
            {
                Game(500);
                befalls();
                string bar = GrainHand.Bar(), stand = Stand;
                Box box = Opens();
                _check(box != null && box.Tells && !None(box.Text), "lieutenant.grain-no-list: no other lord leads a party, " + what + ": the button says why, in a box with one button, and shows no empty list (" + Shown(box) + ")");
                _check(Speaks(bar, OfNobody) && box != null && Holds(box.Text, bar) && Bare(bar) != full, "contract, Bar: " + what + ": it gives that reason, and another than for having no grain (" + (bar ?? "no reason") + ")");
                _check(Presses(box) == null && Stand == stand, "lieutenant.grain-no-list: " + what + ": I press the button, and nothing more comes or has moved (" + Stand + ")");
            }
            // one is enough
            Game(500);
            foreach (Hero h in Five()) Captured(h);
            Freed(Brand);
            Box list = Opens();
            _check(GrainHand.Bar() == null && list?.Whom != null && list.Whom.InquiryElements.Count == 1 && In(list, Brand)?.IsEnabled == true, "lieutenant.grain-no-list: one leads a party again: the list comes, with him alone in it (" + (GrainHand.Bar() ?? "no reason") + "; " + Shown(list) + ")");
            // also one who can't be sent any
            Enters(Brand, Castle); Besieged.Add(Castle);
            list = Opens();
            InquiryElement his = list?.Whom == null ? null : In(list, Brand);
            _check(GrainHand.Bar() == null && list?.Whom != null && list.Whom.InquiryElements.Count == 1 && his != null && !his.IsEnabled && Speaks(his.Hint, OfASiege), "lieutenant.grain-no-list, lieutenant.grain-lord-barred: the only one who leads a party is shut in: the list comes, with him in it and the reason ("
                   + (GrainHand.Bar() ?? "no reason") + "; " + Shown(list) + "; " + his?.Title + " [" + his?.Hint + "])");
        }

        /// <summary>lieutenant.grain-search: the game's box looks for what is typed in the line of each, so his name has to stand in it.</summary>
        private void TheSearchField()
        {
            bool Finds(Box list, Hero h, string typed) => list.Whom.InquiryElements.Any(e => e.Identifier as string == h.StringId && e.Title.ToLower().Contains(typed.ToLower()));
            foreach (int lords in new[] { 1, 2, 5, 45 })
            {
                Game(500);
                if (lords < 5) foreach (Hero h in new[] { Girion, Son, Hired, Cousin }.Take(5 - lords)) Captured(h);
                for (int i = 5; i < lords; i++) SetGrain(Lord("lord_many" + i, "Fram" + (char)('a' + i % 26) + (char)('a' + i / 26) + "ir", i % 2 == 0 ? Brand.Clan : Hired.Clan, 100, 100), i * 7);
                if (lords == 5) { Enters(Son, Castle); Besieged.Add(Castle); }
                Box list = Opens();
                _check(list?.Whom != null && list.Whom.InquiryElements.Count == lords && list.Whom.IsSeachAvailable, "lieutenant.grain-search: " + lords + " lord" + (lords == 1 ? "" : "s") + " in the list: it has the field for searching (" + list?.Whom?.InquiryElements.Count + ", " + list?.Whom?.IsSeachAvailable + ")");
                List<Hero> all = Everyone.Where(h => h != Me && h.Clan.Kingdom == My && h.PartyBelongedTo?.LeaderHero == h).ToList();
                string lost = list?.Whom == null ? "no list" : string.Join(", ", all.Where(h => { string name = BannerlordAgents.Names.Hero(h); return !Finds(list, h, name) || !Finds(list, h, name.Substring(1, 3)) || !Finds(list, h, name.Substring(0, 2)); }).Select(h => BannerlordAgents.Names.Hero(h)));
                _check(all.Count == lords && lost == "", "lieutenant.grain-search: a part of his name finds each of them, " + (lords == 5 ? "one who can't be chosen too" : "for it stands in his line") + " (" + (lost == "" ? "all " + all.Count : "not found: " + lost) + ")");
            }
            // it is only a look: whom I found is chosen as ever
            Game(500);
            Presses(ToTheLast(Hired, "9"));
            _check(To(Hired) == 9 && Loads.Count == 1, "lieutenant.grain-search: he is chosen and sent grain as without it (" + ShownAll + ")");
        }

        private void ThreeQuestions()
        {
            Game(500);
            Way = (a, b) => 57.5;   // 23 hours
            Next();
            int all = Everything;
            string stand = Stand;
            Box whom = Opens(), much = Chooses(whom, Brand);
            _check(whom?.Whom != null && much?.HowMuch != null && Stand == stand, "lieutenant.grain-button: I choose a lord, and the second question is how much; nothing has moved (" + Shown(whom) + "; " + Shown(much) + ")");
            Box sure = Types(much, "41");
            _check(sure != null && sure.Sure && Stand == stand, "lieutenant.grain-button: I type 41, and the third is whether I am sure; still nothing has moved (" + Shown(sure) + "; " + Stand + ")");
            _check(new[] { whom, much, sure }.All(b => b.Pause), "lieutenant.grain-button: the clock stands still at each of them (" + string.Join(", ", new[] { whom, much, sure }.Select(b => b.Pause)) + ")");
            _check(new[] { whom, much, sure }.All(b => b.CanStop), "contract, the boxes: each has a button to stop (" + string.Join(", ", new[] { whom, much, sure }.Select(b => b.CanStop)) + ")");
            _check(Holds(much?.Text, GrainHand.Before(Brand)) && Holds(sure?.Text, GrainHand.Question(Brand, 41)), "contract, Before and Question: they are what stands in the second and the third box (" + much.Text + "; " + sure.Text + ")");
            Box after = Presses(sure);
            GrainLoad l = Loads.FirstOrDefault();
            _check(Loads.Count == 1 && l.Amount == 41 && l.Lord == Brand.StringId && l.Giver == Me.StringId && l.Mine && l.By == "hand" && Near(l.ArrivesAt, Start + 23) && Grain(Me) == 459 && Everything == all,
                   "lieutenant.grain-sure: my yes sends it, 41 to Brand by my own hand, out of my inventory at once (" + Shown(l) + "; " + Stand + ")");
            _check((after == null || after.Tells) && !TwoAtOnce, "lieutenant.grain-button: three questions one after the other, and no fourth after my yes (" + Shown(after) + ")");
            // once more, on purpose, the same: my own hand isn't held to what holds my lieutenant
            Presses(ToTheLast(Brand, "41"));
            _check(Loads.Count == 2 && To(Brand) == 82 && Grain(Me) == 418, "lieutenant.grain-button: asked and answered once more, the same goes once more (" + Stand + ")");
            foreach (Hero h in new[] { Cousin, Hired, Son }) Presses(ToTheLast(h, "5"));
            _check(new[] { Cousin, Hired, Son }.All(h => To(h) == 5) && Grain(Me) == 403, "grain.to-whom: to one of my own clan, to one hired for pay, to one who doesn't head his clan (" + Stand + ")");
            // all I have
            Presses(ToTheLast(Girion, "403"));
            _check(Grain(Me) == 0 && To(Girion) == 403 && Everything == all, "lieutenant.grain-my-own-food: all of my grain can go by my own hand, though I eat 10 a day (" + Stand + ")");
            // Yes without the boxes
            Game();
            string no = GrainHand.Yes(Brand, 60);
            _check(no == null && Loads.Count == 1 && Loads[0].By == "hand" && To(Brand) == 60 && Grain(Me) == 40, "contract, Yes: it sends and gives back nothing (" + (no ?? "null") + "; " + Stand + ")");
            string stands = Stand;
            no = GrainHand.Yes(Brand, 41);
            _check(!None(no) && Has(no, 40) && Stand == stands, "contract, Yes: or it gives back the reason, and nothing has moved: 41 of 40 (" + (no ?? "null") + "; " + Stand + ")");
        }

        private void Stopping()
        {
            for (int at = 1; at <= 3; at++)
            {
                Game(500);
                string stand = Stand;
                Read();
                Box b = Opens();
                if (at > 1) b = Chooses(b, Brand);
                if (at > 2) b = Types(b, "41");
                Box after = Stops(b);
                Clock();
                Until(Start + 30);
                _check(after == null && Stand == stand && Told.Count == 0 && !Read().Any(l => Has(l, 41)), "lieutenant.grain-button: I stop at " + Shown(b) + " No other box comes and nothing has moved, then or later (" + Shown(after) + "; " + Stand + ")");
                Presses(ToTheLast(Girion, "3"));
                _check(To(Girion) == 3 && To(Brand) == 0, "lieutenant.grain-button: and asked anew it begins from the first question (" + ShownAll + ")");
            }
            // the last question left without a yes, and another asked: only that one is sent
            Game(500);
            Box old = ToTheLast(Brand, "41");
            Stops(old);
            Presses(ToTheLast(Girion, "7"));
            _check(To(Girion) == 7 && To(Brand) == 0 && Grain(Me) == 493, "lieutenant.grain-sure: only what I say yes to is sent, not what I left before (" + ShownAll + ")");
        }

        /// <summary>As the button's checks find the window: open or not, and whether the map counts as up.</summary>
        private static string TheWindow()
        {
            return "IsOpen " + LieutenantWindow.IsOpen + ", its layer " + (Field(typeof(LieutenantWindow), "_layer").GetValue(null) == null ? "none" : "a bare one") + ", MapUp " + (LieutenantWindow.MapUp == null ? "null" : LieutenantWindow.MapUp().ToString());
        }

        private void TheButton()
        {
            var vm = new LieutenantVM();
            _check(!None(vm.GrainText), "lieutenant.grain-button: my lieutenant's window has a button with words on it (" + vm.GrainText + ")");
            FieldInfo view = Field(typeof(LieutenantWindow), "_vm"), layer = Field(typeof(LieutenantWindow), "_layer");
            foreach (bool none in new[] { false, true })
            {
                string wanted = none ? "the reason why there is no list" : "the first question";
                // no window open: within the call itself
                Game();
                if (none) SetGrain(Me, 0);
                view.SetValue(null, null);
                layer.SetValue(null, null);
                string stand = Stand, was = TheWindow();
                int before = Boxes.Count;
                new LieutenantVM().ExecuteGrain();
                Box box = Boxes.Count > before ? Boxes[Boxes.Count - 1] : null;
                Next();
                _check(box != null && (none ? box.Tells : box.Whom != null) && Boxes.Count == before + 1 && Stand == stand, "contract, the button: with no window open " + wanted + " comes within the call itself, once (" + Shown(box) + ", " + (Boxes.Count - before) + "; before the call: " + was + "; after it: " + TheWindow() + ")");
                // as if the window were open: the game's screens aren't here, so its layer is a bare one, only what closes it can be seen, and that the map is up is said by its own door
                void WindowOpens(bool map)
                {
                    Game();
                    if (none) SetGrain(Me, 0);
                    vm = new LieutenantVM();
                    view.SetValue(null, vm);
                    layer.SetValue(null, System.Runtime.Serialization.FormatterServices.GetUninitializedObject(layer.FieldType));
                    vm.InputText = "half a sentence";
                    LieutenantWindow.MapUp = () => map;
                }
                try
                {
                    WindowOpens(true);
                    was = TheWindow();
                    stand = Stand;
                    before = Boxes.Count;
                    // a frame may close the window for reasons of its own; so I look before one has run whether it is shut or something in it was asked for
                    List<FieldInfo> marks = typeof(LieutenantWindow).GetFields(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public).Where(f => f.FieldType == typeof(bool) && !f.IsLiteral && !f.IsInitOnly).ToList();
                    List<bool> were = marks.Select(f => (bool)f.GetValue(null)).ToList();
                    vm.ExecuteGrain();
                    bool asked = !LieutenantWindow.IsOpen || marks.Where((f, i) => !were[i] && (bool)f.GetValue(null)).Any();
                    string called = TheWindow();
                    LieutenantWindow.Frame();
                    string framed = TheWindow();
                    box = Boxes.Count > before ? Boxes[Boxes.Count - 1] : null;
                    Next();
                    LieutenantWindow.Frame();
                    LieutenantWindow.Frame();
                    Next();
                    string how = " (before the call: " + was + "; after it: " + called + "; after LieutenantWindow.Frame(): " + framed + ")";
                    _check(asked && !LieutenantWindow.IsOpen, "contract, the button: with the window open, it closes in the next frame" + how);
                    _check(box != null && (none ? box.Tells : box.Whom != null) && Boxes.Count == before + 1 && Stand == stand, "contract, the button: and " + wanted + " comes in that same frame, once: " + Shown(box) + ", " + (Boxes.Count - before) + how);
                    // the map isn't up: the window closes, and what I asked for is dropped; it doesn't come later by itself
                    WindowOpens(false);
                    before = Boxes.Count;
                    vm.ExecuteGrain();
                    for (int i = 0; i < 4; i++) { LieutenantWindow.Frame(); Next(); }
                    int early = Boxes.Count - before;
                    was = TheWindow();
                    LieutenantWindow.MapUp = () => true;
                    for (int i = 0; i < 4; i++) { LieutenantWindow.Frame(); Next(); }
                    _check(early == 0 && Boxes.Count == before, "contract, the button: the map isn't up: no box comes, however many frames pass, nor later when it is up (" + early + ", then " + (Boxes.Count - before) + "; " + was + "; then " + TheWindow() + ")");
                    // pressed again, with the map up
                    WindowOpens(true);
                    before = Boxes.Count;
                    vm.ExecuteGrain();
                    for (int i = 0; i < 4; i++) { LieutenantWindow.Frame(); Next(); }
                    box = Boxes.Count > before ? Boxes[Boxes.Count - 1] : null;
                    _check(box != null && (none ? box.Tells : box.Whom != null) && Boxes.Count == before + 1, "contract, the button: pressed again with the map up, " + wanted + " comes, one and not two (" + (Boxes.Count - before) + ": " + Shown(box) + "; " + TheWindow() + ")");
                }
                finally { view.SetValue(null, null); layer.SetValue(null, null); LieutenantWindow.MapUp = null; }
            }
        }

        private void BeforeITyped()
        {
            Game(0, 0);
            SetGrain(Girion, 38); Send(Girion, Brand, 38);
            SetGrain(Son, 3); Send(Son, Brand, 3);
            SetGrain(Me, 733);
            SetGrain(Brand, 120); SetFood(Brand, Fish, 51); Eats[Brand] = 9;
            Room[Brand] = 2875;
            Way = (a, b) => a == Me.PartyBelongedTo && b == Brand.PartyBelongedTo ? 67.5 : 5000;
            string text = GrainHand.Before(Brand);
            _check(Has(text, 733), "lieutenant.grain-how-much: before I type I read how much grain I have, 733 (" + text + ")");
            _check(SaysDays(text, 19), "lieutenant.grain-how-much: how many days his food lasts, 171 at 9 a day, 19 (" + text + ")");
            _check(Has(text, 287), "lieutenant.grain-how-much: how much more he can carry, 2,875 at 10 a sack, 287 (" + text + ")");
            _check(Has(text, 41), "lieutenant.grain-how-much: what is on its way to him already, 38 and 3, 41 (" + text + ")");
            _check(Has(text, 27), "lieutenant.grain-how-much: how many hours mine would take, a way of 67.5, 27 (" + text + ")");
            _check(text.Contains("Brand"), "lieutenant.grain-how-much: and it names him whose food and way that is (" + text + ")");
            Box b = Chooses(Opens(), Brand);
            _check(b?.HowMuch != null && Has(b.Text, 733, 287, 41, 27) && SaysDays(b.Text, 19), "lieutenant.grain-how-much: all of it stands over the box I type in (" + Shown(b) + ")");
            // another lord's box has his own numbers
            Lasts(Hired, 6); Room[Hired] = 640;
            Way = (a, c) => c == Hired.PartyBelongedTo ? 112.5 : 67.5;
            text = GrainHand.Before(Hired);
            _check(Has(text, 733, 64, 45) && SaysDays(text, 6) && !Has(text, 41) && !Has(text, 287), "lieutenant.grain-how-much: chosen another, it is his food, his room and his way (" + text + ")");
            Eats[Hired] = 0; Room[Hired] = -900;
            text = GrainHand.Before(Hired);
            _check(!Odd(text) && !Speaks(text, @"-\s?\d"), "lieutenant.grain-how-much: he eats nothing and is overloaded already: no number that is none, and no room of less than nothing (" + text + ")");
            string stand = Stand;
            GrainHand.Before(Brand); GrainHand.Question(Brand, 5); GrainHand.Lords(); GrainHand.Bar(); GrainHand.Read("5", out _);
            _check(Stand == stand && Next() == null, "contract, what they say: asked without the boxes they move nothing and show nothing (" + Stand + ")");
        }

        private void TypedIn()
        {
            Game(1500);
            Box box = Chooses(Opens(), Brand);
            string stand = Stand;
            (bool ok, string why) Condition(string typed) { Tuple<bool, string> t = box?.HowMuch?.TextCondition?.Invoke(typed); return t == null ? (true, "the box looks at nothing") : (t.Item1, t.Item2); }
            var said = new Dictionary<string, string>();
            // what can't go on
            foreach (var (typed, what) in new[]
            {
                ("", "nothing"), ("   ", "blanks"), ("0", "zero"), ("-3", "less than nothing"), ("4.5", "four and a half"), ("4,5", "the same as a German writes it"), ("abc", "letters"), ("12abc", "a number and letters"),
                ("99999999999999", "more than a number can hold"), ("1501", "one more than I have"), ("2147483648", "one more than the largest number"), ("4294967296", "a number that begins anew at nothing"), ("4294967337", "a number that begins anew at 41"), ("- 3", "a dash and a number"), ("1 2 3", "three numbers"), ("0.0", "nothing, with a point"), ("0x10", "a number as programs write it")
            })
            {
                string wrong = GrainHand.Read(typed, out int amount);
                (bool ok, string why) = Condition(typed);
                said[typed] = wrong;
                _check(!None(wrong) && !ok && !None(why), "lieutenant.grain-typed: \"" + typed + "\", " + what + ", doesn't go on, and the box says what is wrong with it (" + (wrong ?? "it goes on as " + amount) + "; " + ok + ", " + why + ")");
            }
            string atFirst;
            try { atFirst = GrainHand.Read(null, out _) + (Condition(null).ok ? " (and yet it goes on)" : ""); } catch (Exception e) { atFirst = "it broke: " + e.GetType().Name + " (and yet it goes on)"; }
            _check(!None(atFirst) && !atFirst.Contains("goes on"), "lieutenant.grain-typed: nor does nothing at all, which the game may ask of when the box opens (" + atFirst + ")");
            _check(Has(said["1501"], 1500), "grain.not-smaller: asked for more than I have, I read how much I have (" + said["1501"] + ")");
            _check(Bare(said["0"]) != Bare(said["1501"]) && Bare(said["abc"]) != Bare(said["1501"]), "lieutenant.grain-typed: what is wrong with nothing, with letters and with too much isn't the same (" + said["0"] + " / " + said["abc"] + " / " + said["1501"] + " / " + said["99999999999999"] + ")");
            // what goes on
            foreach (var (typed, is_) in new[] { ("1", 1), ("41", 41), ("1500", 1500), (" 40 ", 40), ("\t7", 7), ("1499", 1499) })
            {
                string wrong = GrainHand.Read(typed, out int amount);
                _check(wrong == null && amount == is_ && Condition(typed).ok, "lieutenant.grain-typed: \"" + typed.Replace("\t", "(tab)") + "\" goes on as " + is_ + " (" + (wrong ?? amount.ToString()) + "; " + Condition(typed) + ")");
            }
            // what may be read either way: as what it says or not at all, never as another number
            foreach (var (typed, is_) in new[] { ("1e3", 1000), ("１２", 12), ("1,000", 1000), ("1.000", 1000), ("1 000", 1000), ("+5", 5), ("007", 7), ("٤٢", 42), ("5.0", 5) })
            {
                string wrong, broke = null;
                int amount = 0;
                try { wrong = GrainHand.Read(typed, out amount); } catch (Exception e) { wrong = null; broke = e.GetType().Name; }
                (bool ok, string why) = Condition(typed);
                _check(broke == null && (wrong == null ? amount == is_ && ok : !None(wrong) && !ok), "lieutenant.grain-typed: \"" + typed + "\" is " + is_ + " or is refused with a word, and never another number (" + (broke ?? wrong ?? amount.ToString()) + ")");
            }
            // pressed all the same
            foreach (string typed in new[] { "0", "-3", "1501", "abc", "4,5" })
            {
                Box after = Types(box, typed);
                _check((after == null || !after.Sure) && Stand == stand, "lieutenant.grain-typed: \"" + typed + "\" doesn't come to the last question, even if it is sent on (" + Shown(after) + ")");
            }
            // what I typed is what is asked and sent
            Box sure = Types(box, " 40 ");
            _check(sure != null && sure.Sure && Has(sure.Text, 40), "lieutenant.grain-sure: \" 40 \" is asked as 40 (" + Shown(sure) + ")");
            Presses(sure);
            _check(To(Brand) == 40 && Grain(Me) == 1460, "lieutenant.grain-sure: and 40 are sent (" + Stand + ")");
            // it goes by what I have, not by what leaves my men their three days
            Game(10);
            Eats[Me] = 100;
            _check(GrainHand.Read("10", out int last) == null && last == 10 && !None(GrainHand.Read("11", out _)), "lieutenant.grain-my-own-food: of ten sacks all ten can be typed, though my men eat 100 a day");
        }

        private void TheLastQuestion()
        {
            Game(903, 0);
            Eats[Me] = 20;
            SetGrain(Brand, 40); SetFood(Brand, Fish, 17); Eats[Brand] = 5;
            Room[Brand] = 1180;
            Way = (a, b) => 77.5;   // 31 hours
            string q = GrainHand.Question(Brand, 163);
            _check(q.Contains("Brand") && Has(q, 163), "lieutenant.grain-sure: the last question names the lord and the amount, 163 (" + q + ")");
            _check(Speaks(q, @"\b(back|recall\w*|undo\w*|undone|revers\w*|return\w*|final\w*|for good|irrevocabl\w*|cancel\w*|chang\w*|stop\w*|once (it|they|the))\b"), "lieutenant.grain-sure: it says that it can't be called back (" + q + ")");
            _check(SaysHour(q, Start + 31, Start), "lieutenant.grain-sure: when it arrives, in 31 hours (" + q + ")");
            _check(SaysDays(q, 44) || SaysDays(q, 44 - 31 / 24.0), "lieutenant.grain-sure: how long his food lasts then, 57 and 163 more at 5 a day, 44 days (" + q + ")");
            _check(Has(q, 45), "lieutenant.grain-sure: what he can't carry of it, 163 with room for 118, 45 (" + q + ")");
            _check(SaysDays(q, 37), "lieutenant.grain-sure: how long my own food lasts without it, 740 at 20 a day, 37 days (" + q + ")");
            Box sure = ToTheLast(Brand, "163");
            _check(sure != null && sure.Sure && Holds(sure.Text, q), "contract, Question: that is what the third box says (" + Shown(sure) + ")");
            Presses(sure);
            _check(To(Brand) == 163 && Loads[0].Amount == 163, "grain.room: it is sent all the same, and all of it (" + ShownAll + ")");
            // he can carry it all: nothing is said that he can't
            Game(903);
            Room[Brand] = 1630;
            string just = GrainHand.Question(Brand, 163);
            Room[Brand] = 1620;
            string over = GrainHand.Question(Brand, 163);
            Room[Brand] = 0;
            string none = GrainHand.Question(Brand, 163);
            _check(over != just && Has(over, 1) && Has(none, 163) && none != just, "lieutenant.grain-sure: room for just as much, for one less and for none are three different things to read (" + just + " | " + over + " | " + none + ")");
            Eats[Brand] = 0; Eats[Me] = 0; Room[Brand] = 1000000;
            string never = GrainHand.Question(Brand, 163);
            _check(!Odd(never) && never.Contains("Brand") && Has(never, 163), "lieutenant.grain-sure: neither he nor I eat anything: no number that is none (" + never + ")");
            // my other food counts for me
            Game(100);
            SetFood(Me, Fish, 150); SetFood(Me, Sheep, 10);
            q = GrainHand.Question(Brand, 60);
            _check(SaysDays(q, 21), "lieutenant.grain-sure: how long my food lasts then counts all of it: 40 grain, 150 fish and 10 sheep at 10 a day, 21 days (" + q + ")");
        }

        /// <summary>The last question when so much food stays with me, all my 100 grain sent; without its numbers.</summary>
        private string WithSoMuchLeft(int fish, double eats)
        {
            SetGrain(Me, 100);
            SetFood(Me, Fish, fish);
            Eats[Me] = eats;
            return GrainHand.Question(Brand, 100);
        }

        private void MyOwnFood()
        {
            string plenty = WithSoMuchLeft(500, 10), just = WithSoMuchLeft(30, 10);
            _check(Bare(just) == Bare(plenty), "lieutenant.grain-my-own-food: my food lasts just three days after it, as long as any giver keeps: I am not warned (" + just + ")");
            _check(Bare(WithSoMuchLeft(31, 10)) == Bare(plenty) && Bare(WithSoMuchLeft(3000, 1000)) == Bare(plenty), "lieutenant.grain-my-own-food: nor with a little more, nor when just three days are 3,000 sacks (" + WithSoMuchLeft(3000, 1000) + ")");
            foreach (var (fish, eats, what) in new[] { (29, 10.0, "2.9 days"), (2999, 1000.0, "one sack of 3,000 less than three days"), (20, 10.0, "two days"), (1, 10.0, "a tenth of a day"), (0, 10.0, "nothing left") })
            {
                string q = WithSoMuchLeft(fish, eats);
                _check(Bare(q) != Bare(plenty) && Bare(q).Length > 0, "lieutenant.grain-my-own-food: my food would last fewer than three days, " + what + ": the last question warns me of it (" + q + ")");
            }
            _check(Bare(WithSoMuchLeft(0, 0)) == Bare(plenty) || !Speaks(WithSoMuchLeft(0, 0), "fewer|less than|warn|starv|hunger"), "lieutenant.grain-my-own-food: when my men eat nothing there is nothing to warn of (" + WithSoMuchLeft(0, 0) + ")");
            // it only warns
            Game();
            Box sure = ToTheLast(Brand, "100");
            bool warned = sure != null && sure.Sure;
            Presses(sure);
            _check(warned && To(Brand) == 100 && Grain(Me) == 0, "lieutenant.grain-my-own-food: it only warns: my yes sends the last sack (" + Stand + ")");
            // before: 100 of 104 days of food aren't few
            Game(1000);
            string much = GrainHand.Question(Brand, 970), less = GrainHand.Question(Brand, 971);
            _check(Bare(much) != Bare(less), "lieutenant.grain-my-own-food: of 1,000 sacks 970 leave three days and 971 don't: only the second is warned of (" + much + " | " + less + ")");
        }

        /// <summary>Whatever comes, I go on as far as it goes; what I read at the end.</summary>
        private Box AsFarAsItGoes(Box b, Hero h, string typed, List<string> read)
        {
            Box last = null;
            for (int i = 0; i < 6 && b != null; i++)
            {
                last = b;
                read.Add(b.Text);
                b = b.Whom != null ? Chooses(b, h) : b.HowMuch != null ? Types(b, typed) : b.Sure ? Presses(b) : null;
            }
            return last;
        }

        private void NoWayByHand()
        {
            Way = (a, b) => b == Brand.PartyBelongedTo ? double.NaN : 50;
            string stand = Stand;
            var read = new List<string>();
            Box last = AsFarAsItGoes(Opens(), Brand, "10", read);
            _check(last != null && last.Tells && !None(last.Text) && Stand == stand, "grain.no-way: where no way leads to him nothing is sent, and I read why in a box with one button (" + Joined(read) + "; " + Stand + ")");
            _check(read.All(t => !Odd(t)), "lieutenant.grain-how-much: and no question on the way there has a number that is none (" + Joined(read) + ")");
            string no = GrainHand.Yes(Brand, 10);
            _check(!None(no) && Speaks(no, OfNoWay) && Stand == stand, "grain.no-way: the reason says that no way leads there (" + no + ")");
            Presses(ToTheLast(Son, "10"));
            _check(To(Son) == 10, "grain.no-way: to another it goes (" + ShownAll + ")");
        }

        /// <summary>What can happen to a lord between two questions, and what the reason must speak of.</summary>
        private (string What, Action<Hero> Befalls, string Speaks)[] Lost => new (string, Action<Hero>, string)[]
        {
            ("he is a prisoner", Captured, OfPrison),
            ("his party is gone", LosesParty, OfNoParty),
            ("he is shut in a besieged castle", h => { Enters(h, Castle); Besieged.Add(Castle); }, OfASiege),
            ("he is shut in a besieged town", h => { Enters(h, Town); Besieged.Add(Town); }, OfASiege),
            ("he is dead", Dies, OfDeath),
            ("he has gone over to another realm", h => Joins(h.Clan, Mordor), OfAnotherRealm),
            ("no way leads to him any more", h => { MobileParty p = h.PartyBelongedTo; Way = (a, b) => b == p ? double.NaN : 50; }, OfNoWay)
        };
        /// <summary>And to me.</summary>
        private (string What, Action Befalls, string Speaks)[] MyOwn => new (string, Action, string)[]
        {
            ("I have one sack too few", () => SetGrain(Me, 40), "40"),
            ("I have none any more", () => SetGrain(Me, 0), OfNoGrain),
            ("my inventory is open", () => InventoryOpen = true, OfMyInventory),
            ("I am a prisoner", () => Captured(Me), OfPrison),
            ("I am shut in a besieged castle", () => { Enters(Me, Castle); Besieged.Add(Castle); }, OfASiege)
        };

        private void YesTooLate()
        {
            var cases = Lost.Select(l => (l.What, Befalls: (Action)(() => l.Befalls(Brand)), l.Speaks)).Concat(MyOwn).ToList();
            foreach (var (what, befalls, speaks) in cases)
            {
                Game();
                Box sure = ToTheLast(Brand, "41");
                bool asked = sure != null && sure.Sure;
                befalls();
                string stand = Stand;
                Told.Clear();
                Read();
                Box after = Presses(sure);
                _check(asked && after != null && after.Tells && Speaks(after.Text, speaks) && Stand == stand && Told.Count == 0, "lieutenant.grain-yes-too-late: between the last question and my yes: " + what + ". Nothing leaves my inventory, and I read why in a box with one button (" + Shown(after) + "; " + Stand + ")");
                string again = GrainHand.Yes(Brand, 41);
                _check(!None(again) && Stand == stand && Speaks(again, speaks) && (after == null || Holds(after.Text, again)), "contract, Yes: " + what + ": it gives back the reason that I read (" + again + ")");
                if (after != null && after.Tells) _check(Presses(after) == null && Stand == stand, "lieutenant.grain-yes-too-late: " + what + ": I press the button, and that is all");
            }
            // earlier: between the first question and the second, and the second and the third
            foreach (var (what, befalls, speaks) in cases)
                foreach (int at in new[] { 1, 2 })
                {
                    Game();
                    Box b = Opens();
                    if (at == 2) b = Chooses(b, Brand);
                    befalls();
                    string stand = Stand;
                    var read = new List<string>();
                    Box last = null;
                    string broke = null;
                    try { last = AsFarAsItGoes(b, Brand, "41", read); } catch (Exception e) { broke = e.GetType().Name + ": " + e.Message; }
                    _check(broke == null && Stand == stand && read.All(t => !Odd(t)), "lieutenant.grain-yes-too-late: before the " + (at == 1 ? "second" : "third") + " question: " + what + ": however far I go on, nothing leaves my inventory (" + (broke ?? Joined(read)) + "; " + Stand + ")");
                }
            // what doesn't matter by then
            Game();
            Box ok = ToTheLast(Brand, "41");
            Captured(Brand);
            Freed(Brand);
            SetGrain(Me, 41);
            Room[Brand] = -50;
            Besieged.Add(Castle);
            Presses(ok);
            _check(To(Brand) == 41 && Grain(Me) == 0, "lieutenant.grain-yes-too-late: he was taken and is free again, I have just enough, he can carry no more, another castle is besieged: it goes (" + Stand + ")");
            // the way has grown: the hour is that of the sending
            Game();
            ok = ToTheLast(Brand, "41");
            Way = (a, b) => 100;
            Presses(ok);
            _check(Loads.Count == 1 && Near(Loads[0].ArrivesAt, Start + 40), "grain.time: the way is the one there is when I say yes (" + ShownAll + ")");
        }

        private void YesTwice()
        {
            Box sure = ToTheLast(Brand, "41");
            Presses(sure);
            Presses(sure);
            Presses(sure);
            _check(Loads.Count == 1 && To(Brand) == 41 && Grain(Me) == 59, "lieutenant.grain-sure: the same yes pressed three times sends once (" + Stand + ")");
            Game();
            // one question is one gift: a yes that couldn't be kept is spent too
            foreach (var (what, befalls, ends) in new (string, Action, Action)[]
            {
                ("my inventory was open", () => InventoryOpen = true, () => InventoryOpen = false),
                ("I had too little", () => SetGrain(Me, 40), () => SetGrain(Me, 100)),
                ("he was shut in", () => { Enters(Brand, Castle); Besieged.Add(Castle); }, () => Besieged.Clear()),
                ("no way led to him", () => Way = (a, b) => double.NaN, () => Way = (a, b) => 50)
            })
            {
                Game();
                sure = ToTheLast(Brand, "41");
                befalls();
                Box told = Presses(sure);
                bool refused = Loads.Count == 0;
                ends();
                Presses(sure);
                Presses(sure);
                _check(refused && told != null && told.Tells && Loads.Count == 0 && Grain(Me) == 100, "lieutenant.grain-sure: my yes couldn't be kept, " + what + ", and that is over: the same yes called again sends nothing (" + Shown(told) + "; " + Stand + ")");
                Presses(ToTheLast(Brand, "41"));
                _check(To(Brand) == 41 && Loads.Count == 1, "lieutenant.grain-sure: asked anew after that, " + what + " no longer, my yes sends it (" + Stand + ")");
            }
        }

        private void ByHandByChance()
        {
            var r = new Random(1230);
            string wrong = null;
            int sent = 0, late = 0, stopped = 0, notTyped = 0, noList = 0;
            Hero[] five = { Girion, Son, Brand, Hired, Cousin };
            var inside = new HashSet<Hero>();
            bool shut = false, open = false;
            Hero noWay = null;
            void Something()
            {
                switch (r.Next(9))
                {
                    case 0: case 1: SetGrain(Me, r.Next(0, 160)); break;
                    case 2: open = !open && r.Next(3) == 0; InventoryOpen = open; break;
                    case 3: { Hero h = five[r.Next(5)]; if (h.PartyBelongedTo != null) { Leaves(h); inside.Remove(h); Captured(h); } else { Freed(h); SetGrain(h, 50); } break; }
                    case 4: { Hero h = five[r.Next(5)]; if (h.PartyBelongedTo == null) break; if (inside.Remove(h)) Leaves(h); else { inside.Add(h); Enters(h, Castle); } break; }
                    case 5: shut = !shut; if (shut) Besieged.Add(Castle); else Besieged.Clear(); break;
                    case 6: noWay = r.Next(2) == 0 ? null : five[r.Next(5)]; break;
                    case 7: if (r.Next(3) == 0) { if (inside.Remove(Me)) Leaves(Me); else { inside.Add(Me); Enters(Me, Town); } } break;
                    case 8: if (r.Next(3) == 0) { if (!Besieged.Remove(Town)) Besieged.Add(Town); } break;
                }
            }
            for (int i = 0; i < 600 && wrong == null; i++)
            {
                r = new Random(4711 + 31 * i);
                if (i % 20 == 0)
                {
                    Game(120, 60);
                    five = new[] { Girion, Son, Brand, Hired, Cousin };
                    inside.Clear(); shut = open = false; noWay = null;
                    Way = (a, b) => noWay != null && b == noWay.PartyBelongedTo ? double.NaN : 25;
                }
                Something(); if (r.Next(3) == 0) Something();
                if (r.Next(6) == 0) { Until(Now + r.Next(1, 14)); }
                bool ICan() => Grain(Me) > 0 && !open && !(inside.Contains(Me) && Besieged.Contains(Town)) && five.Any(h => h.PartyBelongedTo?.LeaderHero == h);
                bool HeCan(Hero h) => h.PartyBelongedTo?.LeaderHero == h && !(inside.Contains(h) && Besieged.Contains(Castle));
                string stand = Stand, step = "walk " + i + ": ";
                int all = Everything, mine = Grain(Me);
                Box b = Opens();
                if (!ICan()) { noList++; if (b == null || !b.Tells || Stand != stand) wrong = step + "I can't send any, and what came was " + Shown(b); if (b != null) Presses(b); continue; }
                if (b?.Whom == null) { wrong = step + "no list though I can: " + Shown(b); continue; }
                foreach (Hero x in five)
                {
                    InquiryElement e = In(b, x);
                    if (x.PartyBelongedTo == null ? e != null : e == null || e.IsEnabled != HeCan(x)) wrong = step + x.StringId + " in the list: " + (e == null ? "no" : e.IsEnabled + " " + e.Hint);
                }
                List<Hero> can = five.Where(HeCan).ToList();
                if (wrong != null || can.Count == 0) { Stops(b); continue; }
                Hero h2 = can[r.Next(can.Count)];
                if (r.Next(9) == 0) { Stops(b); stopped++; if (Stand != stand) wrong = step + "stopped at the list: " + Stand; continue; }
                b = Chooses(b, h2);
                if (h2 == noWay && b != null && b.Tells) { if (Stand != stand) wrong = step + "no way: " + Stand; continue; }
                if (b?.HowMuch == null) { wrong = step + "chosen " + h2.StringId + ": " + Shown(b); continue; }
                if (r.Next(9) == 0) { Stops(b); stopped++; if (Stand != stand) wrong = step + "stopped at how much: " + Stand; continue; }
                int n = r.Next(5) == 0 ? mine : r.Next(-5, 170);
                bool goes = n >= 1 && n <= mine;
                Tuple<bool, string> ok = b.HowMuch.TextCondition(n.ToString(CultureInfo.InvariantCulture));
                if (ok.Item1 != goes) { wrong = step + n + " of " + mine + " typed: " + ok; continue; }
                if (!goes) { notTyped++; Stops(b); continue; }
                b = Types(b, n.ToString(CultureInfo.InvariantCulture));
                if (h2 == noWay && b != null && b.Tells) { if (Stand != stand) wrong = step + "no way: " + Stand; continue; }
                if (b == null || !b.Sure || !Has(b.Text, n)) { wrong = step + n + " typed: " + Shown(b); continue; }
                if (r.Next(9) == 0) { Stops(b); stopped++; if (Stand != stand) wrong = step + "stopped at the last: " + Stand; continue; }
                // at the last moment, every other time, something that stands in the way for certain
                if (r.Next(2) == 0)
                    switch (r.Next(5))
                    {
                        case 0: SetGrain(Me, r.Next(0, n)); break;
                        case 1: InventoryOpen = open = true; break;
                        case 2: inside.Remove(h2); Captured(h2); break;
                        case 3: inside.Add(h2); Enters(h2, Castle); shut = true; Besieged.Add(Castle); break;
                        case 4: noWay = h2; break;
                    }
                else if (r.Next(3) == 0) Something();
                all = Everything; mine = Grain(Me); stand = Stand;
                bool now = ICan() && HeCan(h2) && noWay != h2 && n <= mine;
                int had = To(h2);
                Box end = Presses(b);
                if (now) { sent++; if ((end != null && !end.Tells) || Grain(Me) != mine - n || To(h2) != had + n || Everything != all) wrong = step + n + " to " + h2.StringId + " wasn't sent as it should be: " + Shown(end) + "; " + Stand; }
                else { late++; if (end == null || !end.Tells || None(end.Text) || Stand != stand) wrong = step + n + " to " + h2.StringId + " can't be sent any more: " + Shown(end) + "; before " + stand + "; now " + Stand; }
            }
            _check(wrong == null, "lieutenant.grain-button, lieutenant.grain-yes-too-late: 600 walks through the three questions made by chance, with things happening before and between them: always the right box, and grain moves only at a yes that can still be kept ("
                   + (wrong ?? sent + " sent, " + late + " too late, " + stopped + " stopped, " + notTyped + " typed wrong, " + noList + " without a list") + ")");
            _check(wrong != null || (sent >= 40 && late >= 40 && stopped >= 30 && notTyped >= 30 && noList >= 30), "contract: and in those walks all of it came to pass (" + sent + ", " + late + ", " + stopped + ", " + notTyped + ", " + noList + ")");
        }

        // ==================== by my lieutenant ====================

        private static string Waits => LieutenantGrain.WaitingWords();

        private void AnOrder()
        {
            Game(500);
            Way = (a, b) => 57.5;   // 23 hours
            string stand = Stand;
            int n = Told_(Order("lord_brand", 41));
            _check(Stand == stand && Has(Waits, 41) && Waits.Contains("Brand"), "lieutenant.waits, lieutenant.grain-seen: its order waits until the clock runs: nothing has moved, and it stands among those that wait (" + (Waits ?? "none") + "; " + Stand + ")");
            Clock();
            GrainLoad l = Loads.FirstOrDefault();
            string receipt = Receipt(n);
            _check(Loads.Count == 1 && l.Amount == 41 && l.Lord == Brand.StringId && l.Giver == Me.StringId && l.Mine && l.By == "lieutenant" && Near(l.ArrivesAt, Start + 23) && Grain(Me) == 459 && Waits == null,
                   "lieutenant.grain-on-my-word: the clock runs, and 41 of mine go to Brand (" + Shown(l) + "; " + Stand + "; waiting: " + (Waits ?? "none") + ")");
            _check(Applied(receipt) && Has(receipt, 41) && SaysHour(receipt, Start + 23, Start), "grain.agent-told: the order's answer says how much goes and when it arrives (" + receipt + ")");
            _check(!Orders.Holds(Me.PartyBelongedTo) && !Orders.Holds(Brand.PartyBelongedTo), "lieutenant.grain-nothing-after: my own party has no order by it, nor has his");
            Until(Start + 23);
            _check(Grain(Brand) == 141 && Loads.Count == 0, "grain.arrives: and he has it at its hour (" + Grain(Brand) + ")");
            Done(Order("Girion", 5), Order("lord_son", 6, "", "main_hero"));
            _check(To(Girion) == 5 && To(Son) == 6, "contract, the order: by his name as well as by his id, and my own id does as well as \"ruler\" (" + ShownAll + ")");
            Game(500);
            n = Done(Order("lord_girion", 10), Order("lord_son", 11), Order("lord_cousin", 12), Order("lord_hired", 13));
            _check(To(Girion) == 10 && To(Son) == 11 && To(Cousin) == 12 && To(Hired) == 13 && Enumerable.Range(1, 4).All(i => Applied(Receipt(n, i))), "lieutenant.grain-not-twice: four lords in one answer, two of them of one clan and one of my own: each gets his (" + ShownAll + ")");
            Room[Brand] = 170;
            n = Done(Order("lord_brand", 39));
            _check(To(Brand) == 39 && Has(Receipt(n), 39, 17), "grain.room: he can carry 17 more: 39 go all the same, and the order's answer says 17 (" + Receipt(n) + ")");
            // words of mine that ask for nothing
            stand = Stand;
            n = Typed();
            Answer(n);
            Clock();
            _check(Stand == stand, "lieutenant.only-on-word: an answer without an order moves nothing (" + Stand + ")");
        }

        /// <summary>Words that aren't typed by me in its window, and those typed after them while they are still unanswered: the message's number.</summary>
        private (string What, Func<int> Words, bool BesideToo)[] NotMine => new (string, Func<int>, bool)[]
        {
            ("after a watch", () => { Letter(); Lieutenant.Alert(new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("watch", "Your watch \"bree\": the orcs come.") }, ""); return Number(Wake()); }, false),
            ("when the words come from a file", () => Number(Message("Send Brand 41.", true)), true),
            ("when they come out of a battle", () => Number(Message("Send Brand 41.", false, true)), true),
            ("when words from a file are among those it answers", () => { Message("Send Brand 41.", true); return Number(Message("And hurry.")); }, true),
            ("when words out of a battle are among them", () => { Message("Send Brand 41.", false, true); return Number(Message("And hurry.")); }, true),
            ("when words from a file are among them, sent as the contract has it", () => { FromAFile(); return Typed(); }, true)
        };

        private void NotTyped()
        {
            foreach (var x in NotMine)
            {
                Game(500);
                Purses();
                int n = x.Words();
                string stand = Stand;
                Answer(n, Gives(Order("lord_brand", 41), Beside()));
                bool waits = Waits != null;
                Clock();
                string p = Lieutenant.ProposalWords();
                _check(n > 0 && Stand == stand && !waits && Has(p, 41, 3) && p.Contains("Brand"), "lieutenant.grain-on-my-word: " + x.What + ", sending it only becomes a proposal (#" + n + "; " + Stand + "; " + p + ")");
                _check(Cousin.Gold == (x.BesideToo ? 7 : 0), "gold.else-proposes: " + x.What + ", an order beside it that takes nothing of mine is " + (x.BesideToo ? "given" : "proposed too") + " (" + Cousin.Gold + ")");
                // my yes, typed
                n = Number(Message("Yes, do that."));
                Answer(n, Gives(Order("lord_brand", 41)));
                Clock();
                _check(To(Brand) == 41 && Loads.Count == 1, "lieutenant.grain-on-my-word: and my yes, typed after it, sends it once (" + Stand + ")");
            }
            // words from a file that have had their answer don't hold up what I type later
            Game(500);
            int f = FromAFile();
            Answer(f, "");
            Done(Order("lord_brand", 41));
            _check(To(Brand) == 41, "lieutenant.grain-on-my-word: words from a file are answered, and then I type: it is sent (" + Stand + ")");
            // grain of another lord isn't mine
            Game(500);
            f = FromAFile();
            Answer(f, Gives(Order("lord_brand", 9, "", "lord_girion"), Order("lord_brand", 41)));
            Clock();
            _check(Loads.Count == 1 && !Loads[0].Mine && Loads[0].Amount == 9 && Grain(Me) == 500, "lieutenant.grain-on-my-word: this holds for my own grain: Girion's goes to Brand on words from a file too (" + ShownAll + ")");
            // what it proposes beside what it gives
            Game(500);
            int m = Typed();
            Answer(m, Gives(Order("lord_brand", 41)) + ", " + Proposes(Order("lord_son", 33)));
            Clock();
            string left = Lieutenant.ProposalWords();
            _check(To(Brand) == 41 && To(Son) == 0 && Has(left, 33) && Lines_(left).Count == 1, "lieutenant.only-on-word: what it gives on my word goes, what it proposes beside it waits (" + ShownAll + "; " + left + ")");
        }

        private void Woken()
        {
            Settings.LieutenantRefusals = true;
            Game(500);
            int n = Number(Message("Send grain."));
            Answer(n, Gives(Order("lord_nobody", 5), Order("lord_brand", 41)));
            Clock();
            JObject wake = Wake();
            _check(To(Brand) == 41 && (string)wake?["kind"] == "watch" && Speaks(Words(wake), "lord_nobody"), "lieutenant.refused: an order for my grain that was refused wakes it, with what and why, once the other has gone (" + Seen(wake) + "; " + ShownAll + ")");
            string stand = Stand;
            Answer(Number(wake), Gives(Order("lord_girion", 12)));
            Clock();
            _check(Stand == stand && Has(Lieutenant.ProposalWords(), 12) && Lieutenant.ProposalWords().Contains("Girion"), "lieutenant.wake-proposes: what it would send instead waits for my yes (" + Stand + "; " + Lieutenant.ProposalWords() + ")");
            // changed by me while it waited: nothing went wrong, so there is nothing to wake it for
            Game(500);
            n = Number(Message("Send Brand 41."));
            Answer(n, Gives(Order("lord_brand", 41)));
            n = Number(Message("Make it 30."));
            Answer(n, Gives(Order("lord_brand", 30)));
            Clock();
            wake = Wake();
            _check(To(Brand) == 30 && wake == null, "lieutenant.refused: an order whose place a newer one of mine has taken isn't told as refused (" + Seen(wake) + "; " + ShownAll + ")");
            Settings.LieutenantRefusals = false;
        }

        // ---------- never twice ----------

        private void Once()
        {
            Game(500);
            int n = Done(Order("lord_brand", 20), Order("lord_brand", 30));
            _check(Loads.Count == 1 && (To(Brand) == 20 || To(Brand) == 30), "gold.once, lieutenant.grain-not-twice: one lord named twice in an answer gets it once (" + ShownAll + "; " + Receipt(n) + " / " + Receipt(n, 2) + ")");
            Game(500);
            Done(Order("lord_brand", 20), Order("Brand", 20));
            _check(Loads.Count == 1 && To(Brand) == 20, "gold.once, lieutenant.grain-not-twice: once by his id and once by his name is twice the same lord (" + ShownAll + ")");
            Game(500);
            n = Done(Order("lord_brand", 20));
            Answer(n, Gives(Order("lord_brand", 20), Order("lord_girion", 20)));
            Clock();
            _check(Loads.Count == 1 && To(Brand) == 20 && Grain(Me) == 480, "gold.once, lieutenant.grain-not-twice: a second answer to the same message gives nothing, to him or to another (" + ShownAll + ")");
            Game(500);
            n = Told_(Order("lord_brand", 20));
            Answer(n, Gives(Order("lord_brand", 20)));
            Answer(n, Gives(Order("lord_brand", 35)));
            Clock();
            _check(Loads.Count == 1 && To(Brand) == 20, "gold.once, lieutenant.grain-not-twice: nor while the first still waits for the clock (" + ShownAll + ")");
            Game(500);
            Answer(LastWords + 50, Gives(Order("lord_brand", 20)));
            Clock();
            _check(Loads.Count == 0 && Grain(Me) == 500, "lieutenant.grain-on-my-word: an answer to a message that was never sent gives nothing (" + ShownAll + ")");
        }

        private void Unread()
        {
            Game(500);
            int a = Typed(), b = Typed();
            Answer(a, Gives(Order("lord_girion", 50)));
            Clock();
            Answer(b, Gives(Order("lord_girion", 50), Order("lord_son", 7), Order("lord_brand", 20)));
            Clock();
            string r = Receipt(b);
            _check(To(Girion) == 50 && Refused(r), "gold.unread-answer, lieutenant.grain-not-twice: he got some by an answer I hadn't read when I wrote again: the next answer gives him none (" + ShownAll + "; " + r + ")");
            _check(To(Son) == 7, "lieutenant.grain-not-twice: it goes lord by lord and not clan by clan: another of his clan gets his (" + ShownAll + "; " + Receipt(b, 2) + ")");
            _check(To(Brand) == 20, "gold.unread-answer: and one of another clan (" + ShownAll + "; " + Receipt(b, 3) + ")");
            Done(Order("lord_girion", 50));
            _check(To(Girion) == 100, "gold.asked-again: asked for again in later words it goes (" + ShownAll + ")");
            // the first is still waiting: it can be changed, though I hadn't read of it
            Game(500);
            a = Typed(); b = Typed();
            Answer(a, Gives(Order("lord_girion", 50), Order("lord_brand", 8)));
            Answer(b, Gives(Order("lord_girion", 30), Order("lord_brand", 8)));
            Clock();
            _check(To(Girion) == 30 && To(Brand) == 8 && Loads.Count == 2, "gold.unread-answer: except to change what still waits: 30 for 50, and 8 once (" + ShownAll + ")");
            // three messages before the first answer
            Game(500);
            a = Typed(); b = Typed();
            int c = Typed();
            Answer(a, Gives(Order("lord_girion", 50)));
            Clock();
            Answer(b, Gives(Order("lord_son", 5)));
            Clock();
            Answer(c, Gives(Order("lord_girion", 50), Order("lord_son", 5), Order("lord_brand", 6)));
            Clock();
            _check(To(Girion) == 50 && To(Son) == 5 && To(Brand) == 6, "gold.unread-answer: two answers I hadn't read: neither of the two lords gets it again, a third gets his (" + ShownAll + ")");
            // read by me
            Game(500);
            Done(Order("lord_girion", 50));
            Done(Order("lord_girion", 50), Order("lord_brand", 20));
            _check(To(Girion) == 100 && To(Brand) == 20, "gold.unread-answer: an answer I had read stands in nobody's way: as much again goes on top (" + ShownAll + ")");
            // the case that cost me gold on Dec 21: the clock never stood still, two messages close together
            Game(500);
            a = Typed(); b = Typed();
            string all = Gives(Order("lord_girion", 40), Order("lord_son", 41), Order("lord_brand", 42), Order("lord_cousin", 43));
            Answer(a, all);
            Clock();
            Answer(b, all);
            Clock();
            _check(Loads.Count == 4 && Grain(Me) == 500 - 166, "lieutenant.last-answer: two messages close together, both answered with the same four: each goes once (" + Stand + ")");
        }

        private void LateAnswer()
        {
            Game(500);
            Purses();
            int a = Typed(), b = Typed();
            Answer(b, Gives(Order("lord_girion", 30)));
            Read();
            Answer(a, Gives(Order("lord_girion", 50), Order("lord_brand", 20), Beside()));
            Clock();
            string r = Receipt(a, 2);
            List<string> log = Read();
            _check(To(Girion) == 30 && To(Brand) == 0 && Loads.Count == 1, "gold.late-answer, lieutenant.grain-not-twice: the answer to earlier words comes in after the one to later: none of my grain is sent by it (" + ShownAll + ")");
            _check(Refused(Receipt(a)) && Refused(r) && log.Any(l => l.Contains("Brand") || Has(l, 50) || Has(l, 20)), "gold.late-answer: I am told (" + Joined(log) + "; " + r + ")");
            _check(Cousin.Gold == 7, "gold.late-answer: its other orders are carried out (" + Cousin.Gold + ")");
            Done(Order("lord_brand", 20));
            _check(To(Brand) == 20, "gold.asked-again: asked for again in later words it goes (" + ShownAll + ")");
            // it doesn't undo what the later one changed either: a zero in it takes nothing back
            Game(500);
            a = Typed(); b = Typed();
            Answer(b, Gives(Order("lord_girion", 30)));
            Answer(a, Gives(Order("lord_girion", 0)));
            Clock();
            _check(To(Girion) == 30, "gold.late-answer: nor does it take back what waits by the answer to later words (" + ShownAll + ")");
        }

        // ---------- changed while it waits ----------

        private void AChange()
        {
            Game(500);
            int k1 = Told_(Order("lord_girion", 50), Order("lord_brand", 5));
            Told_(Order("lord_girion", 30));
            string waits = Waits;
            _check(Has(waits, 30, 5) && waits.Contains("Girion") && waits.Contains("Brand"), "lieutenant.grain-while-it-waits: a newer order for the same lord takes the place of the one that waits, the other's stays (" + waits + ")");
            Told_(Order("lord_girion", 60));
            Clock();
            _check(To(Girion) == 60 && To(Brand) == 5 && Loads.Count == 2 && Grain(Me) == 435 && !Applied(Receipt(k1)), "lieutenant.grain-while-it-waits: its amount is the new whole, and only the last one goes, however often it was changed (" + Stand + "; " + Receipt(k1) + ")");
            Game(500);
            Told_(Order("lord_girion", 50));
            int t = Told_(Order("lord_girion", 0));
            waits = Waits;
            Clock();
            _check(waits == null && Loads.Count == 0 && Grain(Me) == 500 && Applied(Receipt(t)), "lieutenant.grain-while-it-waits: an amount of zero takes it back (" + (waits ?? "none waiting") + "; " + Stand + "; " + Receipt(t) + ")");
            foreach (bool zeroFirst in new[] { true, false })
            {
                Game(500);
                Told_(Order("lord_girion", 50));
                string back = Order("lord_girion", 0), brand = Order("lord_brand", 50);
                Told_(zeroFirst ? new[] { back, brand } : new[] { brand, back });
                Clock();
                _check(To(Girion) == 0 && To(Brand) == 50 && Loads.Count == 1, "gold.changed: \"Brand instead\", with the zero " + (zeroFirst ? "first" : "last") + ": only Brand's goes (" + ShownAll + ")");
            }
            Game(500);
            Told_(Order("lord_brand", 40));
            Told_(Order("lord_brand", 40), Order("lord_girion", 1));
            Clock();
            _check(To(Brand) == 40 && To(Girion) == 1 && Loads.Count == 2, "gold.changed: the same order given again while the first waits goes once (" + ShownAll + ")");
            Game(500);
            Told_(Order("Girion", 50));
            Told_(Order("lord_girion", 20));
            Clock();
            _check(To(Girion) == 20 && Loads.Count == 1, "lieutenant.grain-while-it-waits: named by his name first and by his id then, he is the same lord (" + ShownAll + ")");
            Game(500);
            Told_(Order("lord_girion", 50));
            Told_(Order("lord_girion", 25), Order("lord_son", 25));
            Clock();
            _check(To(Girion) == 25 && To(Son) == 25, "gold.changed: split in time with another of his clan, each gets half (" + ShownAll + ")");
            // what was changed isn't weighed any more
            Game(100);
            Told_(Order("lord_girion", 70));
            Told_(Order("lord_girion", 40), Order("lord_brand", 30));
            Clock();
            _check(To(Girion) == 40 && To(Brand) == 30, "lieutenant.grain-together: of 100, with three days kept, 70 can go: 40 and 30 do, for the 70 they replace isn't counted beside them (" + Stand + ")");
            // the new one can't be sent: the old doesn't come back
            Game(100);
            Told_(Order("lord_girion", 50));
            Told_(Order("lord_girion", 5000));
            Clock();
            _check(Loads.Count == 0, "lieutenant.grain-while-it-waits: a newer one that turns out too large has taken the place all the same: nothing goes in place of what I asked last (" + ShownAll + ")");
            // nothing to take back
            Game(500);
            t = Done(Order("lord_girion", 0));
            _check(Refused(Receipt(t)) && Loads.Count == 0 && Grain(Me) == 500, "lieutenant.grain-while-it-waits: zero for one who has nothing waiting is refused and moves nothing (" + Receipt(t) + ")");
        }

        /// <summary>I ask for the first, write again while it waits, the clock runs before the answer: the later comes too late.</summary>
        private int TooLate(string[] first, params string[] later)
        {
            Game(500);
            Told_(first);
            int n = Typed();
            Clock();
            Read();
            Answer(n, Gives(later));
            Clock();
            return n;
        }

        private void ChangeTooLate()
        {
            string[] fifty = { Order("lord_girion", 50) };
            foreach (bool turned in new[] { false, true })
            {
                string less = Order("lord_girion", 30), brand = Order("lord_brand", 9);
                int n = TooLate(fifty, turned ? new[] { brand, less } : new[] { less, brand });
                _check(To(Girion) == 50 && To(Brand) == 0 && Loads.Count == 1 && Refused(Receipt(n)) && Refused(Receipt(n, 2)), "gold.changed-too-late, lieutenant.grain-not-twice: it had left before \"make it 30, and 9 for Brand\" was answered: neither is done, " + (turned ? "Brand's first or not" : "for Brand's may have been meant out of it") + " (" + ShownAll + "; " + Receipt(n) + " / " + Receipt(n, 2) + ")");
                Done(less, brand);
                _check(To(Girion) == 80 && To(Brand) == 9, "gold.asked-again: asked for again in later words both go (" + ShownAll + ")");
            }
            int z = TooLate(fifty, Order("lord_girion", 0), Order("lord_brand", 50), Order("lord_son", 4));
            _check(To(Girion) == 50 && Loads.Count == 1, "gold.changed-too-late: \"Brand instead\" too late: it isn't taken back, and neither Brand nor another gets any (" + ShownAll + "; " + Receipt(z) + " / " + Receipt(z, 2) + ")");
            List<string> log = Read();
            _check(log.Any(l => l.Contains("Girion")) && log.Any(l => l.Contains("Brand")), "lieutenant.grain-told: and I am told of both (" + Joined(log) + ")");
            foreach (int amount in new[] { 50, 70 })
            {
                int n = TooLate(fifty, Order("lord_girion", amount), Order("lord_brand", 9));
                _check(To(Girion) == 50 && To(Brand) == 9, "gold.changed-too-late: " + amount + " in place of 50 that has left is refused alone: it would have made nothing smaller (" + ShownAll + "; " + Receipt(n) + ")");
            }
            // two messages before the first answer
            Game(500);
            int a = Typed(), b = Typed();
            Answer(a, Gives(Order("lord_girion", 50)));
            Clock();
            Answer(b, Gives(Order("lord_girion", 25), Order("lord_brand", 25)));
            Clock();
            _check(To(Girion) == 50 && To(Brand) == 0, "gold.changed-too-late: \"split it with Brand\", written before I had read that it was given, and it had left: Brand gets none on top (" + ShownAll + ")");
            // what I sent by my own hand doesn't count as given already: each message shows what is on its way
            Game(500);
            int h = Typed();
            Presses(ToTheLast(Girion, "50"));
            Answer(h, Gives(Order("lord_girion", 30), Order("lord_brand", 9)));
            Clock();
            _check(To(Girion) == 80 && To(Brand) == 9, "lieutenant.grain-not-twice: 50 sent to him by my own hand between my words and their answer: its 30 go all the same, and another's too (" + ShownAll + ")");
            Game(500);
            Told_(Order("lord_girion", 40));
            Presses(ToTheLast(Girion, "40"));
            Clock();
            _check(To(Girion) == 80 && Loads.Count == 2, "lieutenant.grain-not-twice: nor does it take the place of what waits (" + ShownAll + ")");
            // grain and gold stand apart: what comes too late for the one doesn't stop the other
            foreach (int late in new[] { 0, 30 })
            {
                Game(500);
                Me.Gold = 100000; Brand.Gold = 0;
                Told_(Order("lord_girion", 50));
                int g = Typed();
                Clock();
                Answer(g, Gives(Order("lord_girion", late), Gift("ruler", "lord_brand", 5000)));
                Clock();
                _check(To(Girion) == 50 && Brand.Gold == 5000, "lieutenant.grain-not-twice: \"" + (late == 0 ? "none" : "30") + " for Girion\" comes too late for the grain, and the gold of the same answer is given (" + ShownAll + "; " + Brand.Gold + ")");
                Game(500);
                Me.Gold = 100000; Girion.Gold = 0;
                Told_(Gift("ruler", "lord_girion", 5000));
                g = Typed();
                Clock();
                Answer(g, Gives(Gift("ruler", "lord_girion", late * 100), Order("lord_brand", 9)));
                Clock();
                _check(Girion.Gold == 5000 && To(Brand) == 9, "lieutenant.grain-not-twice: and the other way round, too late for the gold, the grain goes (" + Girion.Gold + "; " + ShownAll + ")");
            }
            // left open, so not checked: an order that comes too late for a lord who can't be sent any by now either, and what that means for the others of its answer
            // other orders of that answer
            Game(500);
            Purses();
            Told_(Order("lord_girion", 50));
            int c = Typed();
            Clock();
            Answer(c, Gives(Order("lord_girion", 0), Beside()));
            Clock();
            _check(Cousin.Gold == 7, "gold.changed-too-late: an order of that answer that isn't for my grain is given (" + Cousin.Gold + ")");
        }

        private void OnceOnItsWay()
        {
            Game(500);
            Done(Order("lord_girion", 50));
            GrainLoad l = Loads[0];
            int n = Done(Order("lord_girion", 0));
            _check(Loads.Count == 1 && Loads[0].Amount == 50 && !Loads[0].Back && Near(Loads[0].ArrivesAt, l.ArrivesAt) && Refused(Receipt(n)), "lieutenant.grain-while-it-waits, grain.at-once: once it is on its way it can't be taken back, and that is refused (" + ShownAll + "; " + Receipt(n) + ")");
            Game(500);
            Presses(ToTheLast(Girion, "50"));
            n = Done(Order("lord_girion", 0));
            _check(To(Girion) == 50 && Loads.Count == 1 && Refused(Receipt(n)), "grain.at-once: nor what I have sent by my own hand (" + ShownAll + "; " + Receipt(n) + ")");
            // its answer read, and another amount named: a new gift on top, also a smaller one
            Game(500);
            Done(Order("lord_girion", 50));
            Done(Order("lord_girion", 30), Order("lord_brand", 9));
            _check(To(Girion) == 80 && To(Brand) == 9, "gold.asked-again, lieutenant.grain-not-twice: his is on its way and I have read so: 30 for him are a new gift on top, and nothing beside it is refused (" + ShownAll + ")");
            Done(Order("lord_girion", 70));
            _check(To(Girion) == 150 && Loads.Count(x => x.Lord == Girion.StringId) == 3, "gold.asked-again: and so are 70 (" + ShownAll + ")");
            // half an hour later it is the same
            Game(500);
            Told_(Order("lord_girion", 50));
            n = Typed();
            Clock();
            At(Start + 0.5);
            Answer(n, Gives(Order("lord_girion", 30)));
            Clock();
            _check(To(Girion) == 50 && Loads.Count == 1 && Loads[0].Amount == 50, "lieutenant.grain-while-it-waits: nor made smaller on its way (" + ShownAll + ")");
        }

        // ---------- a save made in the middle of an answer ----------

        /// <summary>My lieutenant sends Brand 25 of mine; a save is made when they had left and another order of that answer had not had its turn (whole: when all had), and is loaded.</summary>
        private void SavedAndLoaded(string name, bool whole = false)
        {
            Bridge.CampaignId = "my-grain-" + name.Replace(' ', '-');
            Game(500);
            Bridge.History = new History { Load = Bridge.LoadId };
            new BridgeBehavior().RegisterEvents();
            int n = Number(Message("Send Brand 25 of my grain."));
            // whatever kind goes first in an answer, one of the others comes after mine
            Answer(n, Gives(Beside(1), Order("lord_girion", 1, "", "lord_hired"), Order("lord_brand", 25), Order("lord_son", 1, "", "lord_hired"), "{\"lord\": \"lord_son\", \"do\": \"free\"}"));
            if (whole) Clock();
            for (int i = 0; i < 50 && To(Brand) == 0; i++) { Background.DrainToMain(1); Quiet(); }
            int waiting = Lieutenant.WaitingOrders;
            Events.OnBeforeSave();
            Events.OnSaveOver(true, name);
            Background.Ask(() => { Files.FlushAll(); return true; }, 20000, out bool _);
            if (whole ? waiting != 0 : waiting == 0) _check(false, "contract, after a save: it could be saved " + (whole ? "after" : "in the middle of") + " that answer (" + waiting + " waiting, " + ShownAll + ")");
            string old = Bridge.LoadId;
            double at = Now;
            Quiet();
            int next = Background.NewGame();
            Bridge.LoadId = "load-" + ++_load;
            Bridge.History = new History { Load = Bridge.LoadId, Save = name, Found = "marked", Before = new List<HistoryStep> { new HistoryStep { Load = old, Until = at } } };
            Lieutenant.Reset();
            GrainGifts.Reset();
            Lieutenant.Restore(Bridge.History);
            _agent = AgentOf("player_k", "lieutenant", "lieutenant");
            var all = new List<RealmAgent> { _agent, _enemys, _sameRealm };
            Bridge.Configs = all.Select(a => a.Config).ToList();
            Background.PostNewGame(next, () => Put(null, "_all", all, typeof(Agents)));
            CarryOn.AtLoad(name, at);
            Background.Ask(() => true, 20000, out bool _);
            Quiet();
            Letter();
            if (To(Brand) != 25) _check(false, "grain.with-the-save: what was on its way when the save was made is after the load (" + ShownAll + ")");
        }

        private void AfterASave()
        {
            string campaign = Bridge.CampaignId;
            History history = Bridge.History;
            try
            {
                string same = Order("lord_brand", 25);
                SavedAndLoaded("told");
                JObject chat = Message("Well?");
                string notes = Joined((chat?["notes"] as JArray ?? new JArray()).Select(x => (string)x));
                _check(Has(notes, 25) && notes.Contains("Brand"), "gold.after-save, lieutenant.grain-not-twice: the save held an answer's grain but not all of its orders: my lieutenant is told which was sent (" + notes + ")");
                Answer(Number(chat), Gives(same, Order("lord_girion", 5)));
                Clock();
                _check(To(Brand) == 25 && To(Girion) == 5, "gold.after-save: the same again is refused, another lord's goes (" + ShownAll + "; " + Receipt(Number(chat)) + ")");
                chat = Message("Yes, once more.");
                Answer(Number(chat), Gives(same));
                Clock();
                _check(To(Brand) == 50, "gold.after-save, gold.asked-again: once only: asked for again in later words it goes (" + ShownAll + ")");
                SavedAndLoaded("another amount");
                Done(Order("lord_brand", 24));
                _check(To(Brand) == 49, "gold.after-save: another amount isn't the same again (" + ShownAll + ")");
                foreach (var (hours, goes) in new[] { (47, false), (49, true) })
                {
                    SavedAndLoaded("after " + hours);
                    At(Now + hours);
                    Done(same);
                    _check(To(Brand) == (goes ? 50 : 25), "gold.after-save-hours: " + hours + " hours later the same " + (goes ? "goes" : "is still refused") + ": it stands in the way for 48 (" + ShownAll + ")");
                }
                SavedAndLoaded("whole", true);
                Done(same);
                _check(To(Brand) == 50, "gold.after-save: a save that held all of the answer stands in nobody's way (" + ShownAll + ")");
            }
            finally { Bridge.CampaignId = campaign; Bridge.History = history; }
        }

        // ---------- how much ----------

        /// <summary>These orders in one answer can't be done together, and none is: the refusals name what I have and what could go.</summary>
        private void NoneOf(string id, string what, int has, int could, params string[] orders)
        {
            string stand = Stand;
            Read();
            int n = Done(orders);
            List<string> receipts = Enumerable.Range(1, orders.Length).Select(i => Receipt(n, i)).ToList(), log = Read();
            _check(Stand == stand && receipts.All(Refused), id + ": " + what + ": none of it is sent (" + Stand + "; " + Joined(receipts) + ")");
            _check(receipts.Any(r => Has(r, has, could)) && Has(Joined(log), has, could), id + ": " + what + ": the refusal says that I have " + has + " and that " + could + " could go, to my lieutenant and to me (" + Joined(receipts) + "; " + Joined(log) + ")");
        }

        private void Together()
        {
            Game(100);
            NoneOf("lieutenant.grain-together", "of 100 with three days kept 70 can go, and 40 and 40 are asked", 100, 70, Order("lord_brand", 40), Order("lord_girion", 40));
            NoneOf("lieutenant.grain-together", "one more than can go, in three parts", 100, 70, Order("lord_brand", 30), Order("lord_girion", 30), Order("lord_son", 11));
            NoneOf("grain.not-smaller", "71 alone, and no smaller amount goes instead", 100, 70, Order("lord_brand", 71));
            Done(Order("lord_brand", 40), Order("lord_girion", 20), Order("lord_son", 10));
            _check(To(Brand) == 40 && To(Girion) == 20 && To(Son) == 10 && Grain(Me) == 30, "lieutenant.grain-together: just as much as can go goes (" + Stand + ")");
            // what I have changes between the answer and the clock
            Game(100);
            int n = Told_(Order("lord_brand", 40), Order("lord_girion", 25));
            SetGrain(Me, 60);
            Clock();
            _check(Loads.Count == 0 && Grain(Me) == 60 && Refused(Receipt(n)) && Refused(Receipt(n, 2)), "lieutenant.grain-together: some of mine was sold before the clock ran: of 60 only 30 can go, and none of the 65 does, not even the 25 (" + Stand + "; " + Receipt(n) + " / " + Receipt(n, 2) + ")");
            // two answers, each weighed by itself when its turn comes
            Game(200);
            Told_(Order("lord_brand", 80), Order("lord_girion", 20));
            n = Told_(Order("lord_son", 50), Order("lord_cousin", 40));
            Clock();
            _check(To(Brand) == 80 && To(Girion) == 20 && To(Son) == 0 && To(Cousin) == 0 && Refused(Receipt(n)) && Refused(Receipt(n, 2)), "lieutenant.grain-together: two answers wait: the first takes 100 of the 170 that can go, and of the second's 90 none goes, not the 50 alone (" + Stand + "; " + Receipt(n) + ")");
            // gold beside it
            Game(100);
            Me.Gold = 0;
            Done("{\"lord\": \"ruler\", \"do\": \"gift\", \"target\": \"lord_brand\", \"amount\": 50000}", Order("lord_brand", 20));
            _check(To(Brand) == 20, "lieutenant.grain-together: it is my grain that is weighed together: gold in the same answer that my purse can't pay doesn't stop it (" + ShownAll + ")");
            Game(100);
            Me.Gold = 100000;
            Brand.Gold = 0;
            Done("{\"lord\": \"ruler\", \"do\": \"gift\", \"target\": \"lord_brand\", \"amount\": 50000}", Order("lord_brand", 80));
            _check(To(Brand) == 0 && Brand.Gold == 50000 && Me.Gold == 50000, "lieutenant.grain-together: nor the other way round (" + ShownAll + "; " + Brand.Gold + ")");
        }

        private void DaysKept()
        {
            Game(100);
            NoneOf("lieutenant.grain-keeps-most", "one order keeps a day and the other five: five hold for both, so 50 can go, not 51", 100, 50, Order("lord_brand", 30, Keeps(1)), Order("lord_girion", 21, Keeps(5)));
            NoneOf("lieutenant.grain-keeps-most", "five days named first and one last: five all the same", 100, 50, Order("lord_brand", 30, Keeps(5)), Order("lord_girion", 21, Keeps(1)));
            NoneOf("lieutenant.grain-keeps-most", "six named in the middle of three", 100, 40, Order("lord_brand", 20, Keeps(2)), Order("lord_girion", 10, Keeps(6)), Order("lord_son", 11, Keeps(1)));
            Done(Order("lord_brand", 30, Keeps(5)), Order("lord_girion", 20, Keeps(1)));
            _check(To(Brand) == 30 && To(Girion) == 20 && Grain(Me) == 50, "lieutenant.grain-keeps-most: 50 do (" + Stand + ")");
            Game(100);
            NoneOf("lieutenant.grain-keeps-most", "one names six days and the other none: six hold for both", 100, 40, Order("lord_brand", 20), Order("lord_girion", 21, Keeps(6)));
            // an order without a number keeps every giver's three
            Game(100);
            NoneOf("lieutenant.grain-keeps-most", "one names a day and the other none: the other keeps every giver's three, so 70 can go", 100, 70, Order("lord_brand", 30, Keeps(1)), Order("lord_girion", 41));
            NoneOf("lieutenant.grain-keeps-most", "the one without a number first, and the other names none to keep", 100, 70, Order("lord_brand", 30), Order("lord_girion", 41, Keeps(0)));
            Done(Order("lord_brand", 30, Keeps(1)), Order("lord_girion", 40));
            _check(To(Brand) == 30 && To(Girion) == 40 && Grain(Me) == 30, "lieutenant.grain-keeps-most: and 70 do (" + Stand + ")");
            Game(100);
            Done(Order("lord_brand", 90, Keeps(1)));
            _check(To(Brand) == 90, "lieutenant.grain-keeps-most: alone in its answer an order that names a day keeps one (" + Stand + ")");
            // the days of one that fails for its lord don't count, nor of one that takes grain back
            foreach (bool first in new[] { true, false })
            {
                foreach (var (what, id) in new[] { ("a prisoner", "lord_son"), ("one no way leads to", "lord_cousin"), ("a stranger", "lord_nobody") })
                {
                    Game(100);
                    Captured(Son);
                    Way = (a, b) => b == Cousin.PartyBelongedTo ? double.NaN : 50;
                    string fails = Order(id, 5, Keeps(9)), goes = Order("lord_girion", 70), more = Order("lord_girion", 71);
                    int k = Done(first ? new[] { fails, more } : new[] { more, fails });
                    string why = Receipt(k, first ? 2 : 1);
                    bool none = Loads.Count == 0 && Has(why, 100, 70);
                    Done(first ? new[] { fails, goes } : new[] { goes, fails });
                    _check(none && To(Girion) == 70 && Loads.Count == 1, "lieutenant.grain-keeps-most: nine days named for " + what + ", " + (first ? "first" : "last") + " in the answer: that order fails for its lord and its days don't count: 70 can go and not 71 (" + Stand + "; " + why + ")");
                }
                Game(100);
                Told_(Order("lord_son", 10));
                string back = Order("lord_son", 0, Keeps(9)), sends = Order("lord_girion", 70);
                Told_(first ? new[] { back, sends } : new[] { sends, back });
                Clock();
                _check(To(Girion) == 70 && To(Son) == 0, "lieutenant.grain-keeps-most: nor nine days named by one that takes grain back, " + (first ? "first" : "last") + " in the answer (" + Stand + ")");
            }
            Game(100);
            NoneOf("grain.keep-days", "no days named: three are kept", 100, 70, Order("lord_brand", 71));
            Game(100);
            Done(Order("lord_brand", 60, Keeps(0)), Order("lord_girion", 40, Keeps(0)));
            _check(Grain(Me) == 0 && To(Brand) == 60 && To(Girion) == 40, "grain.keep-days: with none kept all of it goes (" + Stand + ")");
            Game(100);
            SetFood(Me, Fish, 25);
            NoneOf("grain.keeps-food", "25 fish count too: 95 of 100 can go", 100, 95, Order("lord_brand", 96));
            Done(Order("lord_brand", 95));
            _check(To(Brand) == 95 && Bags(Me).GetItemNumber(Fish) == 25, "grain.keeps-food: and 95 do, the fish stay (" + Stand + ")");
            // beyond the limits
            Game(1000);
            NoneOf("grain.keep-days", "45 days asked, thirty are the most", 1000, 700, Order("lord_brand", 701, Keeps(45)));
            int n = Done(Order("lord_brand", 700, Keeps(45)));
            _check(To(Brand) == 700 && Has(Receipt(n), 30), "grain.keep-days: 45 days are taken as 30, and the order's answer says so (" + Receipt(n) + ")");
            Game(100);
            n = Done(Order("lord_brand", 100, Keeps(-4)));
            _check(To(Brand) == 100, "grain.keep-days: fewer than none are none (" + Receipt(n) + ")");
        }

        // ---------- one that fails ----------

        private void FailsAlone()
        {
            foreach (var x in Lost)
                foreach (bool first in new[] { true, false })
                {
                    Game(100);
                    x.Befalls(Brand);
                    int n = Done(first ? new[] { Order("lord_brand", 41), Order("lord_girion", 60) } : new[] { Order("lord_girion", 60), Order("lord_brand", 41) });
                    string r = Receipt(n, first ? 1 : 2);
                    _check(To(Girion) == 60 && To(Brand) == 0 && Refused(r) && Speaks(r, x.Speaks), "lieutenant.grain-fails-alone: " + x.What + ": his " + (first ? "order, the first," : "order, the last,") + " is refused with the reason, and the 60 for another go: his 41 aren't weighed with them (" + ShownAll + "; " + r + ")");
                }
            // me: then none can go
            foreach (var x in MyOwn.Skip(2))
            {
                Game();
                x.Befalls();
                string stand = Stand;
                int n = Done(Order("lord_brand", 5), Order("lord_girion", 6));
                _check(Stand == stand && Refused(Receipt(n)) && Refused(Receipt(n, 2)) && Speaks(Receipt(n), x.Speaks), "grain.not-out-of-a-siege, grain.inventory-open: " + x.What + ": my lieutenant can't send any either, and is told why (" + Stand + "; " + Receipt(n) + ")");
            }
            // both
            Game(500);
            Captured(Brand);
            Enters(Son, Castle); Besieged.Add(Castle);
            Done(Order("lord_brand", 1), Order("lord_cousin", 2), Order("lord_son", 3), Order("lord_girion", 4), Order("lord_nobody", 5), Order("lord_gothmog", 6), Order("main_hero", 7), Order("lord_hired", 8));
            _check(To(Cousin) == 2 && To(Girion) == 4 && To(Hired) == 8 && Loads.Count == 3, "lieutenant.grain-fails-alone: of eight in one answer the three that can be sent are, and five aren't: a prisoner, one shut in, a stranger, an enemy and myself (" + ShownAll + ")");
        }

        private void WhileItWaits()
        {
            foreach (var x in Lost)
            {
                Game();
                int n = Told_(Order("lord_brand", 41), Order("lord_girion", 6));
                x.Befalls(Brand);
                Clock();
                _check(To(Brand) == 0 && To(Girion) == 6 && Refused(Receipt(n)) && Speaks(Receipt(n), x.Speaks) && Grain(Me) == 94, "lieutenant.grain-fails-alone: before the clock runs, " + x.What + ": his is refused, the other goes (" + Stand + "; " + Receipt(n) + ")");
            }
            foreach (var x in MyOwn)
            {
                Game();
                int n = Told_(Order("lord_brand", 41), Order("lord_girion", 6));
                x.Befalls();
                string stand = Stand;
                Clock();
                _check(Stand == stand && Refused(Receipt(n)) && Refused(Receipt(n, 2)) && Speaks(Receipt(n), x.Speaks) && Waits == null, "lieutenant.grain-together: before the clock runs, " + x.What + ": nothing is sent, and it is told why (" + Stand + "; " + Receipt(n) + ")");
            }
            // by the time it counts all is well again
            Game();
            Told_(Order("lord_brand", 41));
            Enters(Brand, Castle); Besieged.Add(Castle); InventoryOpen = true;
            Besieged.Clear(); InventoryOpen = false;
            Clock();
            _check(To(Brand) == 41, "lieutenant.waits: what was in the way only while it waited doesn't count (" + ShownAll + ")");
        }

        private void AName()
        {
            Lord("lord_t1", "Dushgar", Brand.Clan, 100, 100);
            Lord("lord_t2", "Dushgar", Hired.Clan, 100, 100);
            int n = Done(Order("Gir", 1), Order("lord_", 2), Order("Dushgar", 3), Order("Gothmog", 4), Order("Nobody", 5), Order("Brand", 6));
            string[] r = Enumerable.Range(1, 6).Select(i => Receipt(n, i)).ToArray();
            _check(Loads.Count == 1 && To(Brand) == 6, "lieutenant.grain-whole-name: a part of a name, a part of an id, a name two lords have, an enemy's and nobody's send nothing; the whole name beside them does (" + ShownAll + ")");
            _check(Refused(r[0]) && r[0].Contains("Girion"), "gold.whole-name: for the part of a name the refusal names him it could mean (" + r[0] + ")");
            _check(Refused(r[2]) && r[2].Contains("lord_t1") && r[2].Contains("lord_t2"), "gold.whole-name: and the two who share one, so that it can choose by the id (" + r[2] + ")");
            _check(new[] { 1, 3, 4 }.All(i => Refused(r[i])), "lieutenant.grain-whole-name: each is refused by itself (" + Joined(r) + ")");
            Done(Order("lord_t2", 7));
            _check(To(Who("lord_t2")) == 7 && To(Who("lord_t1")) == 0, "gold.whole-name: by his id one of the two gets it (" + ShownAll + ")");
            n = Done(Order("main_hero", 8), Order("ruler", 8), Order("Aragorn", 8), Raw("", "8"), "{\"do\": \"grain\", \"lord\": \"ruler\", \"amount\": 8}");
            _check(Loads.Count == 2 && Enumerable.Range(1, 5).All(i => Refused(Receipt(n, i))), "grain.any-lord: none goes to myself, by whatever name, nor to nobody (" + ShownAll + "; " + Joined(Enumerable.Range(1, 5).Select(i => Receipt(n, i))) + ")");
        }

        // ---------- what comes after, and where it may come from ----------

        private void WhatComesAfter()
        {
            Settings.LieutenantRefusals = true;
            // told: in the receipts, or in what wakes it
            bool ToldSo(IEnumerable<string> lines, JObject wake, string verb) => lines.Any(l => Speaks(l, @"\b" + verb + @"\b") && Speaks(l, "REFUSED|not given|n't given|no next|by itself|left out|dropped|not carried|not done|n't done")) || Speaks(Words(wake), @"\b" + verb + @"\b");
            foreach (var (what, next, verb) in new[]
            {
                ("gold from one lord to another", Beside(), "gift"), ("more of my grain for another", Order("lord_girion", 6), "grain"), ("a march of my own party", "{\"do\": \"goto\", \"at\": \"castle_mine\"}", "goto")
            })
            {
                Game(500);
                Purses();
                NewLines("lieutenant");
                int n = Number(Message("Do that."));
                Answer(n, Gives(Then(Order("lord_brand", 41), next)));
                Clock();
                List<string> lines = NewLines("lieutenant");
                JObject wake = Wake();
                _check(To(Brand) == 41 && Loads.Count == 1, "lieutenant.grain-nothing-after: the grain goes, though an order is written that is to come after it: " + what + " (" + ShownAll + ")");
                _check(Cousin.Gold == 0 && To(Girion) == 0 && !Orders.Holds(Me.PartyBelongedTo), "lieutenant.grain-nothing-after: that isn't given (" + Cousin.Gold + "; " + ShownAll + "; " + Orders.Holds(Me.PartyBelongedTo) + ")");
                _check(ToldSo(lines, wake, verb), "lieutenant.grain-nothing-after: and my lieutenant is told so (" + Joined(lines) + "; " + Seen(wake) + ")");
            }
            // mine as what comes after another's
            Game(500);
            Purses();
            NewLines("lieutenant");
            int m = Number(Message("Do that."));
            Answer(m, Gives(Then(Beside(), Order("lord_brand", 41))));
            Clock();
            List<string> after = NewLines("lieutenant");
            JObject woken = Wake();
            _check(Cousin.Gold == 7 && Loads.Count == 0 && Grain(Me) == 500, "contract, GrainOrder.ForRuler: my grain as the next order after another lord's isn't sent, the first is given (" + Cousin.Gold + "; " + Stand + ")");
            _check(ToldSo(after, woken, "grain"), "lieutenant.refused-next: and it is told so (" + Joined(after) + "; " + Seen(woken) + ")");
            Settings.LieutenantRefusals = false;
        }

        private void NotOutOfItsAnswer()
        {
            void No(string what, Func<(string status, string reason)> gives)
            {
                string stand = Stand;
                var (status, reason) = gives();
                _check(status == "refused" && !None(reason) && Stand == stand, "grain.who-gives, contract, GrainOrder.ForRuler: " + what + " takes none of my grain (" + status + ": " + reason + "; " + Stand + ")");
            }
            Purses();
            foreach (string me in new[] { "ruler", "main_hero" })
            {
                No("another agent of my own realm, naming me \"" + me + "\",", () => By("player_k", Order("lord_brand", 20, "", me)));
                No("the agent of another realm, naming me \"" + me + "\",", () => By("mordor", Order("lord_shagrat", 20, "", me)));
                No("the agent of another realm, for a lord of mine, naming me \"" + me + "\",", () => By("mordor", Order("lord_brand", 20, "", me)));
                No("a zero that nobody asked for, naming me \"" + me + "\",", () => By("player_k", Order("lord_brand", 0, "", me)));
            }
            // it goes by the order itself, not by the name of its file
            int n = Typed();
            No("an order that only bears the name of an answer's file", () =>
            {
                AgentChannel.AgentOrder a = AgentChannel.OrderFrom(JObject.Parse(Order("lord_brand", 20)), null, -1, "chat-" + n + ".json");
                a.Realm = "player_k";
                string status = null, reason = null;
                Orders.FromAgent(a, (s, r) => { status = s; reason = r; });
                Clock();
                return (status, reason);
            });
            // and while one of its own waits, another agent's changes nothing of it
            Told_(Order("lord_brand", 41));
            string waits = Waits;
            By("player_k", Order("lord_brand", 0));
            _check(To(Brand) == 41, "grain.who-gives: while my lieutenant's waits, another agent can't take it back (" + waits + "; " + ShownAll + ")");
            // the next order of an agent's
            Game();
            Purses();
            var (first, said) = By("player_k", Then(Beside(), Order("lord_brand", 20)));
            _check(first == "applied" && Cousin.Gold == 7 && Loads.Count == 0 && Grain(Me) == 100, "contract, GrainOrder.ForRuler: nor as the next order of an agent's: the first is given, mine isn't (" + first + ": " + said + "; " + Stand + ")");
            // a file in my lieutenant's folder that answers no message of mine
            Game();
            void Scan() => Background.Ask(() => { _agent.Channel.Scan(); return true; }, 20000, out bool _);
            Scan();
            string f = Path.Combine(_dir, "lieutenant", "orders", "poke-7.json");
            File.WriteAllText(f, "{\"poke\": 7, \"summary\": \"Grain.\", \"orders\": [" + Order("lord_brand", 20) + "]}");
            File.SetLastWriteTimeUtc(f, DateTime.UtcNow.AddSeconds(-1));
            Scan();
            Clock();
            Scan();
            Clock();
            _check(Loads.Count == 0 && Grain(Me) == 100, "contract, GrainOrder.ForRuler: nor out of a file in my lieutenant's folder that answers no message of mine (" + Stand + ")");
            // its answer read out of its folder, and the same file in another agent's
            foreach (var (whose, gets) in new[] { ("another agent's of my realm", false), ("my lieutenant's own", true) })
            {
                Game();
                RealmAgent of = gets ? _agent : _sameRealm;
                Background.Ask(() => { of.Channel.Scan(); return true; }, 20000, out bool _);
                n = Typed();
                f = Path.Combine(of.Config.ChannelDir, "orders", "chat-" + n + ".json");
                File.WriteAllText(f, "{\"chat\": " + n + ", \"say\": \"As you say.\", " + Gives(Order("lord_brand", 20)) + "}");
                File.SetLastWriteTimeUtc(f, DateTime.UtcNow.AddSeconds(-1));
                Background.Ask(() => { of.Channel.Scan(); return true; }, 20000, out bool _);
                Clock();
                _check(To(Brand) == (gets ? 20 : 0), "lieutenant.grain-on-my-word: an answer to my words that lies in " + whose + " folder " + (gets ? "sends it" : "sends none") + " (" + Stand + ")");
            }
        }

        private void OddAmounts()
        {
            foreach (string amount in new[] { null, "-5", "-1", "\"forty\"", "null", "true", "[41]", "{}", "1e300", "4294967337", "2147483648" })
            {
                Game();
                string stand = Stand;
                int n = Done(Raw("lord_brand", amount));
                _check(Stand == stand && Refused(Receipt(n)), "grain.not-smaller: my lieutenant's order with " + (amount == null ? "no amount" : "an amount of " + amount) + " sends nothing (" + Stand + "; " + Receipt(n) + ")");
            }
            Game();
            int q = Done(Raw("lord_brand", "\"41\""));
            _check(Loads.Count == 0 && Refused(Receipt(q)) || To(Brand) == 41, "contract, the order: an amount in quotes is that amount or is refused, never another (" + ShownAll + "; " + Receipt(q) + ")");
            foreach (string amount in new[] { null, "-5", "\"none\"" })
            {
                Game();
                Told_(Order("lord_brand", 41));
                Told_(Raw("lord_brand", amount));
                Clock();
                _check(To(Brand) == 41, "lieutenant.grain-while-it-waits: only an amount of zero takes back what waits, not " + (amount == null ? "an order without one" : "one of " + amount) + " (" + ShownAll + ")");
            }
        }

        private void InShadow()
        {
            foreach (RealmAgent a in new[] { _agent, _sameRealm }) a.Config.Mode = "shadow";
            string stand = Stand;
            int n = Told_(Order("lord_brand", 41));
            Clock();
            _check(Stand == stand && Told.Count == 0 && !Applied(Receipt(n)), "contract, GrainOrder.ForRuler: in shadow mode it hears so, and nothing moves (" + Stand + "; " + Receipt(n) + ")");
        }

        // ---------- what it proposes, reads and tells ----------

        private const string Marked = "won't be given";
        private string Proposed(params string[] orders)
        {
            int n = Typed();
            Answer(n, Proposes(orders));
            Clock();
            return Lieutenant.ProposalWords();
        }
        private static List<string> Lines_(string proposal) => (proposal ?? "").Split('\n').Where(l => l.StartsWith("- ", StringComparison.Ordinal)).ToList();

        private void AProposal()
        {
            Game(5000);
            string stand = Stand, p = Proposed(Order("lord_brand", 1234, Keeps(7)));
            _check(Lines_(p).Count == 1 && p.Contains("Brand") && Has(p, 1234, 7) && !p.Contains(Marked), "lieutenant.grain-proposal: a proposal shows to whom, how much and how many days of food my party keeps, 7 (" + p + ")");
            _check(Stand == stand && Waits == null, "lieutenant.only-on-word: and moves nothing while it waits for my yes (" + Stand + "; " + (Waits ?? "none waiting") + ")");
            p = Proposed(Order("lord_brand", 41));
            _check(Has(p, 41, 3), "lieutenant.grain-proposal: the days nobody named are three (" + p + ")");
            p = Proposed(Order("lord_brand", 41, Keeps(45)));
            _check(Has(p, 41, 30), "lieutenant.proposal-whole: 45 days are shown within their limits, 30 (" + p + ")");
            p = Proposed(Order("lord_brand", 41, Keeps(0)));
            string three = Proposed(Order("lord_brand", 41, Keeps(3)));
            _check(Has(p, 41) && SaysNone(p) && p != three, "lieutenant.grain-proposal: that none are kept is shown too, and otherwise than three are (" + p + "; " + three + ")");
            p = Proposed(Order("lord_brand", 41, Keeps(2)), Order("lord_girion", 52, Keeps(6)));
            List<string> two = Lines_(p);
            _check(two.Count == 2 && Has(two[0], 41) && two[0].Contains("Brand") && Has(two[1], 52) && two[1].Contains("Girion"), "lieutenant.grain-proposal: two orders are two lines, each with its lord and its amount (" + p + ")");
            _check(two.Count == 2 && two.All(l => Has(l, 6)), "lieutenant.grain-keeps-most, lieutenant.grain-proposal: one names two days and the other six: shown as it would be given, six are kept for both (" + p + ")");
            two = Lines_(p = Proposed(Order("lord_brand", 41, Keeps(1)), Order("lord_girion", 52)));
            _check(two.Count == 2 && two.All(l => Has(l, 3)), "lieutenant.grain-keeps-most, lieutenant.grain-proposal: one names a day and the other none: three are kept for both, and shown (" + p + ")");
            Told_(Order("lord_son", 19));
            p = Proposed(Order("lord_son", 0));
            _check(p.Contains("Bain") && Speaks(p, @"\b(back|withdraw\w*|cancel\w*|undo|drop\w*|call\w* off|no longer|after all|stop\w*|nothing)\b") && !p.Contains(Marked), "lieutenant.grain-proposal: a zero is shown as what it is, one taken back (" + p + ")");
            Game(5000);
            p = Proposed(Raw("lord_brand", null));
            _check(p.Contains(Marked) && p.Contains("Brand"), "lieutenant.proposal-whole: one without an amount is marked as one that can't be given (" + p + ")");
            p = Proposed("{\"do\": \"grain\", \"lord\": \"ruler\", \"amount\": 41}");
            _check(p.Contains(Marked), "lieutenant.proposal-whole: and one that names nobody (" + p + ")");
            p = Proposed(Then(Order("lord_brand", 41), Beside(77)));
            _check(p.Contains(Marked) && Has(p, 41, 77), "lieutenant.grain-nothing-after, lieutenant.proposal-whole: what is to come after it is shown and marked (" + p + ")");
            p = Proposed(Then(Beside(77), Order("lord_brand", 41)));
            _check(p.Contains(Marked) && Has(p, 41, 77), "lieutenant.proposal-whole: my grain as what comes after another's order is shown and marked (" + p + ")");
            p = Proposed(Order("lord_brand", 41, ", \"colour\": \"red\", \"wait_hours\": 88"));
            _check(p.Contains("not used") && p.Contains("colour") && Has(p, 88), "lieutenant.proposal-whole: what is written in vain is named as not used (" + p + ")");
            p = Proposed(Order("lord_brand", 41, "", "main_hero"));
            _check(Has(p, 41, 3) && !p.Contains(Marked), "lieutenant.grain-proposal: my own id is me there too (" + p + ")");
            // my yes
            Game(5000);
            Proposed(Order("lord_brand", 41, Keeps(4)));
            Done(Order("lord_brand", 41, Keeps(4)));
            _check(To(Brand) == 41 && Lieutenant.ProposalWords() == "", "lieutenant.only-on-word: my yes sends it, and it waits no longer (" + ShownAll + "; " + Lieutenant.ProposalWords() + ")");
        }

        private void WhatItReads()
        {
            Game(2000, 0);
            Way = (a, b) => 57.5;
            Presses(ToTheLast(Girion, "41"));
            Way = (a, b) => 100;
            Done(Order("lord_brand", 17));
            SetGrain(Hired, 333); Send(Hired, Son, 333);
            SetGrain(Me, 900); Eats[Me] = 30;
            string w = LieutenantGrain.Words();
            _check(Has(w, 900), "lieutenant.grain-seen: each message tells it how much grain I have, 900 (" + w + ")");
            _check(SaysDays(w, 30), "lieutenant.grain-seen: how many days my food lasts, 30 at 30 a day (" + w + ")");
            _check(Has(w, 810), "lieutenant.grain-seen: how much it could send, with three days kept 810 (" + w + ")");
            _check(Has(w, 41) && w.Contains("Girion") && SaysHour(w, Start + 23, Start) && Has(w, 17) && w.Contains("Brand") && SaysHour(w, Start + 40, Start), "lieutenant.grain-seen: what of mine is on its way with its hour, sent by my own hand and by it (" + w + ")");
            _check(!Has(w, 333) || w.Contains("Dernhelm"), "lieutenant.grain-seen: not what other lords send each other, as if it were mine (" + w + ")");
            SetFood(Me, Fish, 30);
            w = LieutenantGrain.Words();
            _check(SaysDays(w, 31) && Has(w, 840, 900), "lieutenant.grain-seen: other food counts for my days and for what can go, 31 and 840, but isn't grain (" + w + ")");
            // it turns round
            Captured(Girion);
            Until(Start + 24);
            w = LieutenantGrain.Words();
            _check(Has(w, 41) && SaysHour(w, Start + 46, Now), "lieutenant.grain-seen: mine that has turned round is on its way still, back to me, with the hour it is back (" + w + "; " + ShownAll + ")");
            Until(Start + 47);
            SetGrain(Me, 900);
            w = LieutenantGrain.Words();
            _check((!Has(w, 41) && !Has(w, 17)) || Speaks(w, "arrived|reached|came back|is back|was given|has been given"), "lieutenant.grain-seen: what has arrived or is back is on its way no longer (" + w + ")");
            // what waits
            _check(Waits == null, "contract, WaitingWords: nothing waits: none (" + (Waits ?? "none") + ")");
            Told_(Order("lord_cousin", 26), Order("lord_brand", 27));
            _check(Has(Waits, 26, 27) && Waits.Contains("Halbarad") && Waits.Contains("Brand"), "lieutenant.grain-seen: which orders for it still wait (" + (Waits ?? "none") + ")");
            Clock();
            _check(Waits == null && Has(LieutenantGrain.Words(), 26, 27), "lieutenant.grain-seen: sent, they wait no longer and are on their way (" + LieutenantGrain.Words() + ")");
            Game(100);
            Told_(Order("lord_brand", 5000), Order("lord_nobody", 6));
            Clock();
            _check(Waits == null, "lieutenant.grain-seen: refused, they wait no longer either (" + (Waits ?? "none") + ")");
            // the odd cases
            Game(0);
            w = LieutenantGrain.Words();
            _check(!None(w) && !Odd(w) && SaysNone(w), "lieutenant.grain-seen: that I have none is told too (" + w + ")");
            Game(100);
            Eats[Me] = 0;
            _check(!Odd(LieutenantGrain.Words()), "lieutenant.grain-seen: when my men eat nothing, no number that is none (" + LieutenantGrain.Words() + ")");
            Enters(Me, Castle); Besieged.Add(Castle);
            bool shut = !None(LieutenantGrain.Words());
            Leaves(Me);
            InventoryOpen = true;
            _check(shut && !None(LieutenantGrain.Words()), "contract, Words: there are some as long as I lead a party, besieged or with my inventory open");
            InventoryOpen = false;
            Captured(Me);
            _check(LieutenantGrain.Words() == null, "contract, Words: and none when I lead no party and nothing of mine is on its way (" + LieutenantGrain.Words() + ")");
            Game(500);
            Way = (a, b) => 57.5;
            Done(Order("lord_brand", 41));
            Captured(Me);
            w = LieutenantGrain.Words();
            _check(Has(w, 41) && w.Contains("Brand") && SaysHour(w, Start + 23, Start), "lieutenant.grain-seen: I am a prisoner, but some of mine is on its way still: it is told what and when all the same (" + w + ")");
            Until(Start + 23);
            _check(LieutenantGrain.Words() == null, "contract, Words: once that has arrived there is nothing more to tell (" + LieutenantGrain.Words() + ")");
            Game(500);
            Done(Order("lord_brand", 41));
            Captured(Brand);
            Captured(Me);
            Until(Start + 45);
            w = LieutenantGrain.Words();
            _check(Loads.Count == 1 && Loads[0].Back && Has(w, 41), "contract, Words: nor as long as some that is back waits until I am free (" + w + "; " + ShownAll + ")");
            Game(500);
            Told_(Order("lord_brand", 41));
            Captured(Me);
            _check(Has(Waits, 41), "lieutenant.grain-seen: an order that waits is told when I am a prisoner too (" + (Waits ?? "none waiting") + ")");
        }

        private void EveryMessage()
        {
            Game(733);
            string Grain_(JObject chat) => (string)chat?["grain"];
            string Waiting_(JObject chat) => (string)chat?["grain_waiting"];
            JObject one = Message("One."), two = Message("Two.");
            string w = LieutenantGrain.Words();
            _check(!None(w) && Grain_(one) == w && Has(w, 733), "contract, chat.json: the message has the section on my grain (" + Grain_(one) + ")");
            _check(Grain_(two) == w, "lieutenant.grain-seen: each message has it, whether it changed or not (" + Grain_(two) + ")");
            _check(Waiting_(one) == null, "contract, chat.json: nothing waits, and nothing is said of it (" + Waiting_(one) + ")");
            Answer(Number(two), Gives(Order("lord_brand", 41)));
            JObject three = Message("Three."), four = Message("Four.");
            _check(Has(Waiting_(three), 41) && Waiting_(three).Contains("Brand") && Waiting_(four) == Waiting_(three), "lieutenant.grain-seen: what waits for the clock stands in each message until it runs (" + Waiting_(three) + "; " + Waiting_(four) + ")");
            Clock();
            JObject five = Message("Five.");
            _check(Waiting_(five) == null && Has(Grain_(five), 41, 692), "lieutenant.grain-seen: and then among what is on its way, with what I have left (" + Grain_(five) + ")");
            Answer(Number(five));
            Letter();
            Lieutenant.Alert(new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("watch", "Your watch \"bree\": the orcs come.") }, "");
            JObject wake = Wake();
            _check(wake != null && Grain_(wake) == LieutenantGrain.Words(), "lieutenant.grain-seen: a message its watches write has it too (" + Seen(wake) + ", " + Grain_(wake) + ")");
            Captured(Me);
            JObject prison = Message("Six.");
            _check(Has(Grain_(prison), 41), "lieutenant.grain-seen: when I am a prisoner, what is on its way still stands in the message (" + Grain_(prison) + ")");
            Until(Start + 21);
            prison = Message("Seven.");
            _check(prison != null && Grain_(prison) == null, "contract, chat.json: and when I lead no party and nothing of mine is on its way there is none (" + Grain_(prison) + ")");
        }

        private void ToldInTheLog()
        {
            Game(500);
            Way = (a, b) => 57.5;
            var window = new List<string>();
            List<string> Read() { List<string> l = base.Read(); window.AddRange(InTheWindow); return l; }
            Read();
            Done(Order("lord_brand", 41));
            string log = Joined(Read());
            _check(log.Contains("Brand") && Has(log, 41) && SaysHour(log, Start + 23, Start) && Has(log, 459), "lieutenant.grain-told: my lieutenant sends grain of mine: my message log says to whom, how much, when it arrives and what I have left, 459 (" + log + ")");
            _check(Told.Count(t => t.Kind == "grain_sent") == 1 && Told[0].Realm == "player_k", "grain.i-am-told: and the realm's history has it once (" + Joined(Told.Select(t => t.ToString())) + ")");
            // changed
            Game(500);
            Told_(Order("lord_brand", 58));
            Read();
            Told_(Order("lord_brand", 36));
            log = Joined(Read());
            Clock();
            string sent = Joined(Read());
            _check((log + sent).Contains("Brand") && Has(log + sent, 36, 464), "lieutenant.grain-told: it changes it, and I read to whom, how much now and what I have left (" + log + "; " + sent + ")");
            _check(Has(log + sent, 58) || Speaks(log + sent, "chang|instead|in (its|his|the) place|in place|replac|no longer|anew|another amount"), "lieutenant.grain-told: and that it was changed (" + log + "; " + sent + ")");
            // taken back
            Game(500);
            Told_(Order("lord_brand", 58));
            Read();
            Told_(Order("lord_brand", 0));
            Clock();
            log = Joined(Read());
            _check(log.Contains("Brand") && Has(log, 58) && Speaks(log, @"\b(back|withdr\w*|cancel\w*|no longer|not sent|won't|after all|keep\w*|stay\w*|call\w* off|drop\w*)\b"), "lieutenant.grain-told: it takes it back, and I read whose and how much (" + log + ")");
            // can't be sent
            foreach (var x in Lost)
            {
                Game(500);
                x.Befalls(Brand);
                Read();
                Done(Order("lord_brand", 41));
                List<string> l = Read();
                _check(l.Any(t => t.Contains("Brand") && Speaks(t, x.Speaks)), "lieutenant.grain-told: it can't send it, " + x.What + ", and I read why (" + Joined(l) + ")");
            }
            Game(100);
            Read();
            Done(Order("lord_brand", 71));
            log = Joined(Read());
            _check(log.Contains("Brand") && Has(log, 100, 70), "lieutenant.grain-told: more than can go: whom it was for, what I have and what could go (" + log + ")");
            Game(500);
            Read();
            Done(Order("Gir", 41));
            log = Joined(Read());
            _check(log.Contains("Gir") && log.Length > 10, "lieutenant.grain-told: a name that isn't whole: I read that it wasn't sent (" + log + ")");
            Game(500);
            InventoryOpen = true;
            Read();
            Done(Order("lord_brand", 41));
            log = Joined(Read());
            _check(log.Contains("Brand") && Speaks(log, OfMyInventory), "lieutenant.grain-told: my inventory is open: I read why it wasn't sent (" + log + ")");
            Game(500);
            Done(Order("lord_brand", 41));
            Read();
            Done(Order("lord_brand", 0));
            log = Joined(Read());
            _check(log.Contains("Brand"), "lieutenant.grain-told: it can't take back what is on its way, and I read so (" + log + ")");
            _check(!window.Any(l => Speaks(l, "grain")), "lieutenant.grain-told: my lieutenant's window has my words and its answers and nothing of all this (" + Joined(window.Where(l => Speaks(l, "grain")).Distinct().Take(5)) + ")");
        }

        /// <summary>Does the text name this full hour, and not the one before it in which the grain falls due?</summary>
        private bool NamesOnly(string text, double hour)
            => SaysHour(text, hour, Now) && !text.Contains(BannerlordAgents.Text.When(hour - 1)) && !text.Contains(BannerlordAgents.Calendar.WhenShort(hour - 1));

        private void TheFullHour()
        {
            Game(500);
            At(Start + 0.4);
            Way = (a, b) => 57.5;   // 23 hours: it falls due at 24 minutes past, and is there at the full hour after that
            string q = GrainHand.Question(Brand, 41);
            _check(NamesOnly(q, Start + 24), "grain.full-hour: asked at 16:24 of a way of 23 hours, the last question names the full hour at which it is there, 16:00, not 15:24 (" + q + ")");
            Read();
            Presses(ToTheLast(Brand, "41"));
            string log = Joined(Read());
            _check(NamesOnly(log, Start + 24) && Loads.Count == 1 && Near(Loads[0].ArrivesAt, Start + 24), "grain.full-hour: so does my message log when it has left by my own hand (" + log + "; " + ShownAll + ")");
            int n = Done(Order("lord_girion", 42));
            log = Joined(Read());
            _check(NamesOnly(log, Start + 24), "grain.full-hour: and when my lieutenant has sent it (" + log + ")");
            _check(NamesOnly(Receipt(n), Start + 24), "grain.full-hour: the answer to its order (" + Receipt(n) + ")");
            string w = LieutenantGrain.Words();
            _check(NamesOnly(w, Start + 24), "grain.full-hour: and what each message tells it of what is on its way (" + w + ")");
            Until(Start + 23);
            bool notYet = Grain(Brand) == 100;
            Captured(Girion);
            Until(Start + 24);
            _check(notYet && Grain(Brand) == 141, "grain.full-hour: that is the hour at which he has it (" + Grain(Brand) + ")");
            w = LieutenantGrain.Words();
            _check(Has(w, 42) && NamesOnly(w, Start + 47), "grain.full-hour: turned round it is due at 46 hours and 24 minutes: back at the full hour after that (" + w + "; " + ShownAll + ")");
        }

        private void ALoadBetween()
        {
            Game(500);
            Told_(Order("lord_brand", 41));
            Load();
            _check(Waits == null, "contract, a load: what waited is forgotten (" + (Waits ?? "none") + ")");
            Clock();
            _check(Loads.Count == 0 && Grain(Me) == 500, "contract, a load: and isn't sent in the loaded game when the clock runs (" + Stand + ")");
            int n = Typed();
            Load();
            Answer(n, Gives(Order("lord_brand", 41)));
            Clock();
            _check(Loads.Count == 0 && Grain(Me) == 500, "contract, a load: an answer to words from before it sends nothing (" + Stand + ")");
            Done(Order("lord_brand", 12));
            _check(To(Brand) == 12, "contract, a load: words typed after it do (" + Stand + ")");
            Game(500);
            Told_(Order("lord_brand", 41));
            LieutenantGrain.Reset();
            _check(Waits == null, "contract, Reset: nothing waits after it (" + (Waits ?? "none") + ")");
            Clock();
            _check(Loads.Count == 0 && Grain(Me) == 500, "contract, Reset: and nothing that waited is sent (" + Stand + ")");
            // what it had given before the load is done; the same afterwards is a new gift
            Game(500);
            Done(Order("lord_brand", 41));
            JArray kept = JArray.Parse(GrainGifts.KeepForSave().ToString());
            Load();
            GrainGifts.Reset();
            GrainGifts.AtLoad(kept);
            Done(Order("lord_brand", 41));
            _check(To(Brand) == 82 && Grain(Me) == 418, "gold.unread-answer: after a load, what a whole answer had sent before it stands in nobody's way (" + Stand + ")");
        }

        // ---------- the whole, by chance ----------

        /// <summary>One order for my grain as it has to stand by the rules.</summary>
        private sealed class Due
        {
            public int Chat, Amount;
            public Hero To;
            /// <summary>The days it names (null: none).</summary>
            public int? Keep;
            public override string ToString() => "#" + Chat + " " + Amount + " to " + To.StringId;
        }
        private sealed class Written
        {
            /// <summary>The last answer I had read when I wrote it, and what waited then.</summary>
            public int Read;
            public bool File;
            public List<Due> Waiting;
            /// <summary>The days all orders of its answer name (null: none); one that fails for its lord or takes grain back names others, which don't count.</summary>
            public int? Keep;
        }

        /// <summary>
        /// Some hundred answers made by chance, in and out of turn, changed, taken back, too late, too large, with lords taken and shut in between, my own hand, and loads; what must leave my inventory is
        /// worked out here once more by the rules alone and held against what does. Where the rules leave a case open it isn't let happen.
        /// </summary>
        private void ByChance()
        {
            var happened = new SortedDictionary<string, int>();
            void Note(string what, int times = 1) { happened.TryGetValue(what, out int n); happened[what] = n + times; }
            string wrong = null;
            int answers = 0;
            for (int seed = 1; seed <= 40 && wrong == null; seed++)
            {
                var r = new Random(seed * 7);
                Game(r.Next(120, 500), 60);
                Hero[] four = { Girion, Son, Brand, Cousin }, five = { Girion, Son, Brand, Cousin, Hired };
                var written = new SortedDictionary<int, Written>();
                var open = new List<int>();
                List<Due> standing = new List<Due>(), went = new List<Due>();
                var inside = new HashSet<Hero>();
                Hero noWay = null;
                int read = -1, total = Everything;
                Way = (a, b) => noWay != null && b == noWay.PartyBelongedTo ? double.NaN : 25;
                var steps = new Queue<string>();
                void Step(string s) { steps.Enqueue(s); if (steps.Count > 16) steps.Dequeue(); }
                bool HeCan(Hero h) => h.PartyBelongedTo?.LeaderHero == h && !(inside.Contains(h) && Besieged.Contains(Castle)) && h != noWay;
                bool Before(Written m, int chat, Due p) => m.Waiting.Contains(p) || (p.Chat > m.Read && p.Chat != chat);
                // what the clock must send
                List<Due> ByTheRules(bool note)
                {
                    void Noted(string what, int times = 1) { if (note) Note(what, times); }
                    var sends = new List<Due>();
                    var gone = new List<Due>(went);
                    int grain = Grain(Me), food = AllFood(Me);
                    foreach (IGrouping<int, Due> answer in standing.GroupBy(d => d.Chat))
                    {
                        Written m = written[answer.Key];
                        var good = new List<Due>();
                        bool cut = false;
                        foreach (Due d in answer)
                        {
                            if (!HeCan(d.To)) { Noted("refused for its lord"); continue; }
                            List<Due> twice = gone.Where(p => p.To == d.To && Before(m, answer.Key, p)).ToList();
                            bool less = twice.Any(p => d.Amount < p.Amount);
                            if (twice.Count > 0) { cut |= less; Noted(less ? "a change too late" : "not given twice"); continue; }
                            good.Add(d);
                        }
                        if (cut) { if (good.Count > 0) Noted("refused beside a change too late", good.Count); continue; }
                        if (good.Count == 0) continue;
                        int sum = good.Sum(d => d.Amount), can = InventoryOpen ? 0 : Math.Max(0, Math.Min(grain, food - (m.Keep ?? 3) * 10));
                        if (sum > can) { Noted(InventoryOpen ? "refused for my open inventory" : "too much together"); continue; }
                        grain -= sum;
                        food -= sum;
                        sends.AddRange(good);
                        gone.AddRange(good);
                    }
                    return sends;
                }

                for (int step = 0; step < 80 && wrong == null; step++)
                {
                    // words, answers and the clock in every order: 0 I write, 5 it answers, 10 the clock runs, the others are what befalls us
                    int what = r.Next(20);
                    if (open.Count > 0 && standing.Count > 0) what = new[] { 10, 10, 0, 5, 5 }[r.Next(5)];
                    else if (open.Count > 0 && r.Next(5) != 0) what = r.Next(4) == 0 ? 0 : 5;
                    else if (standing.Count > 0 && r.Next(5) != 0) what = r.Next(2) == 0 ? 0 : 10;
                    if (what < 4 && open.Count < 2)
                    {
                        bool file = open.Count == 0 && r.Next(7) == 0;
                        int n = file ? FromAFile() : Typed();
                        written[n] = new Written { Read = read, File = file, Waiting = standing.ToList() };
                        open.Add(n);
                        Step((file ? "from a file #" : "typed #") + n);
                    }
                    else if (what < 9 && open.Count > 0)
                    {
                        bool file = written[open[0]].File;
                        int n = open.Count == 2 && (file || r.Next(4) == 0) ? open[1] : open[0];
                        open.Remove(n);
                        if (file) open.Clear();   // the later answer answers them too
                        Written m = written[n];
                        m.Keep = r.Next(3) == 0 ? r.Next(0, 6) : (int?)null;
                        bool late = n < read, only = written.Any(x => x.Value.File && x.Key > m.Read && x.Key <= n);
                        var asked = new List<Due>();
                        // often one who has got some since I wrote: that is where it goes wrong
                        foreach (Hero h in four.Select(x => (x, went.Any(p => p.To == x && Before(m, n, p)) && r.Next(4) != 0 ? 0 : r.Next(1, 100))).OrderBy(x => x.Item2).Select(x => x.x).Take(r.Next(1, 4)).ToList())
                        {
                            bool waits = standing.Any(d => d.To == h), tooLate = went.Any(p => p.To == h && Before(m, n, p));
                            if (tooLate && !HeCan(h)) continue;   // refused for himself or for coming too late: which of the two counts for the others is left open
                            asked.Add(new Due { Chat = n, To = h, Amount = !only && !late && HeCan(h) && (waits || tooLate) && r.Next(3) == 0 ? 0 : r.Next(8) == 0 ? r.Next(80, 400) : r.Next(1, 60) });
                            Due last = asked[asked.Count - 1];
                            last.Keep = HeCan(h) && last.Amount > 0 ? m.Keep : r.Next(3) == 0 ? (int?)null : r.Next(0, 31);
                        }
                        // a zero that comes too late refuses the others: whether one of those still changes what waits is left open
                        bool backTooLate = asked.Any(d => d.Amount == 0 && !standing.Any(o => o.To == d.To));
                        if (backTooLate) asked.RemoveAll(d => standing.Any(o => o.To == d.To));
                        int before = Grain(Me);
                        string on = ShownAll;
                        Step("answer to #" + n + (late ? " (late)" : "") + (only ? " (file)" : "") + (m.Keep != null ? ", " + m.Keep + " days" : "") + ": " + string.Join(", ", asked.Select(d => d.Amount + " " + d.To.StringId)));
                        Answer(n, Gives(asked.Select(d => Order(d.To.StringId, d.Amount, d.Keep != null ? Keeps(d.Keep.Value) : "")).ToArray()));
                        answers++;
                        read = Math.Max(read, n);
                        if (Grain(Me) != before || ShownAll != on) { wrong = "something left while the clock stood still: " + Stand; break; }
                        if (only) Note("only proposed");
                        else if (late) Note("an answer out of turn");
                        else
                        {
                            foreach (Due d in asked.Where(x => x.Amount == 0)) if (standing.RemoveAll(o => o.To == d.To) > 0) Note("taken back"); else Note("taken back too late");
                            if (!backTooLate)
                                foreach (Due d in asked.Where(x => x.Amount > 0)) { if (standing.RemoveAll(o => o.To == d.To) > 0) Note("changed"); standing.Add(d); }
                        }
                        string words = Waits;
                        List<Due> goes = ByTheRules(false);   // one that can't be sent may be refused at once, or when its turn comes
                        if ((standing.Count == 0 && words != null) || goes.Any(d => !Has(words, d.Amount) || !words.Contains(BannerlordAgents.Names.Hero(d.To)))) wrong = "waiting: " + (words ?? "none") + ", by the rules: " + (goes.Count == 0 ? "none" : string.Join(", ", goes));
                    }
                    else if (what < 14 && standing.Count > 0)
                    {
                        List<Due> sends = ByTheRules(true);
                        int had = Grain(Me);
                        var there = new HashSet<int>(Loads.Select(l => l.Id));
                        Clock();
                        string its = string.Join(", ", Loads.Where(l => !there.Contains(l.Id)).Select(l => l.Amount + " " + l.Lord + (l.By == "lieutenant" && l.Mine ? "" : " by " + l.By)).OrderBy(x => x, StringComparer.Ordinal)),
                               mine = string.Join(", ", sends.Select(d => d.Amount + " " + d.To.StringId).OrderBy(x => x, StringComparer.Ordinal));
                        Step("the clock runs: " + (mine == "" ? "nothing" : mine));
                        if (its != mine) wrong = "sent: " + (its == "" ? "nothing" : its) + "; by the rules: " + (mine == "" ? "nothing" : mine) + "; I had " + had;
                        else if (Grain(Me) != had - sends.Sum(d => d.Amount)) wrong = "I have " + Grain(Me) + " of " + had;
                        else if (Waits != null) wrong = "still waiting: " + Waits;
                        Note("sent", sends.Count);
                        went.AddRange(sends);
                        standing.Clear();
                    }
                    else if ((what == 14 || what == 15) && standing.Count == 0)   // while the clock stands still nothing befalls a lord
                    {
                        Hero h = five[r.Next(5)];
                        if (h.PartyBelongedTo == null) { Freed(h); SetGrain(h, 60); Step(h.StringId + " free"); }
                        else if (r.Next(2) == 0) { inside.Remove(h); Captured(h); Step(h.StringId + " taken"); }
                        else if (inside.Remove(h)) { Leaves(h); Step(h.StringId + " out"); }
                        else { inside.Add(h); Enters(h, Castle); Step(h.StringId + " inside"); }
                        total = Everything;
                    }
                    else if (what == 16 && standing.Count == 0)
                    {
                        if (r.Next(2) == 0) { if (!Besieged.Remove(Castle)) Besieged.Add(Castle); Step("the castle " + (Besieged.Count > 0 ? "besieged" : "free")); }
                        else { InventoryOpen = !InventoryOpen && r.Next(2) == 0; noWay = r.Next(3) == 0 ? five[r.Next(5)] : null; Step("inventory " + InventoryOpen + ", no way to " + (noWay?.StringId ?? "nobody")); }
                    }
                    else if (what == 17 && standing.Count == 0)
                    {
                        SetGrain(Me, r.Next(60, 500));
                        total = Everything;
                        Step("I have " + Grain(Me));
                    }
                    else if (what == 18)
                    {
                        // by my own hand, to one whom my lieutenant sends nothing
                        int n = r.Next(1, 90), had = Grain(Me), his = To(Hired);
                        bool can = !InventoryOpen && HeCan(Hired) && n <= had;
                        string no = GrainHand.Yes(Hired, n);
                        Step("by hand " + n + ": " + (no ?? "sent"));
                        if ((no == null) != can || Grain(Me) != (can ? had - n : had) || To(Hired) != (can ? his + n : his)) wrong = "by my own hand " + n + " of " + had + ": " + (no ?? "sent") + ", by the rules " + can + "; " + Stand;
                        if (can) Note("by my own hand");
                    }
                    else if (what == 19 && r.Next(3) == 0)
                    {
                        string on = ShownAll;
                        JArray kept = JArray.Parse((GrainGifts.KeepForSave() ?? new JArray()).ToString());
                        Load();
                        GrainGifts.Reset();
                        GrainGifts.AtLoad(kept);
                        Step("saved and loaded");
                        Note("saved and loaded");
                        foreach (int n in open) Answer(n, Gives(Order("lord_brand", 1), Order("lord_girion", 2)));
                        Clock();
                        if (ShownAll != on) wrong = "after the load " + ShownAll + ", before it " + on;
                        written.Clear(); open.Clear(); standing.Clear(); went.Clear();
                        read = -1;
                    }
                    else if (open.Count == 0 && standing.Count == 0 && went.Count == 0 || (open.Count == 0 && standing.Count == 0 && r.Next(4) == 0))
                    {
                        Until(Now + r.Next(1, 12));
                        Step("hours pass");
                        Note("hours passed");
                    }
                    if (wrong == null && Everything != total) wrong = Everything + " sacks in all, " + total + " before";
                }
                if (wrong != null) wrong = "seed " + seed + ": " + wrong + "; before it: " + string.Join("; ", steps);
            }
            _check(wrong == null, "lieutenant.grain-not-twice, lieutenant.grain-together, lieutenant.grain-fails-alone, lieutenant.grain-while-it-waits: " + answers + " answers made by chance, with loads and my own hand between them: what leaves my inventory is always what the rules send, and what I have, what is on its way and what was given stay the same in all ("
                   + (wrong ?? string.Join(", ", happened.Select(h => h.Value + " " + h.Key))) + ")");
            var wanted = new Dictionary<string, int>
            {
                ["sent"] = 200, ["changed"] = 50, ["taken back"] = 20, ["taken back too late"] = 10, ["a change too late"] = 20, ["refused beside a change too late"] = 5, ["not given twice"] = 10, ["an answer out of turn"] = 20,
                ["only proposed"] = 20, ["too much together"] = 20, ["refused for its lord"] = 20, ["refused for my open inventory"] = 10, ["by my own hand"] = 20, ["saved and loaded"] = 10
            };
            _check(wrong != null || wanted.All(w => happened.TryGetValue(w.Key, out int n) && n >= w.Value), "contract: and in those games all of it came to pass (" + string.Join(", ", wanted.Where(w => !happened.TryGetValue(w.Key, out int n) || n < w.Value).Select(w => w.Key)) + ")");
        }
    }
}
