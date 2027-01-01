using System;
using System.Collections.Generic;
using System.Linq;
using BannerlordAgents;
using BannerlordAgents.Battle;
using Newtonsoft.Json.Linq;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>My side of a battle that isn't one: what the talk is given and what it asks for are lists here.</summary>
        internal sealed class MadeUpSide : IMySide
        {
            public MyLevel Level { get; set; } = MyLevel.Orders;
            public double Pace => 0.25;
            public double Old => 60;
            public bool There { get; set; } = true;
            public bool Fight { get; set; } = true;
            public bool Over { get; set; }
            private double _t;
            /// <summary>This member fails from now on.</summary>
            public string Breaks;
            private void May(string what) { if (Breaks == what) throw new System.InvalidOperationException(what + " failed"); }
            public double T { get { May("T"); return _t; } set => _t = value; }
            public BattleAbout About { get; } = new BattleAbout { Kind = "field battle", Place = "Osgiliath", Date = "Autumn 13, 1089", Side = "defender", OwnMen = 900, TheirMen = 1500, TheirLords = { new BattleLord { Name = "Gothmog", Men = 1500 } } };
            public BattleFrameOfReference Frame { get; } = new BattleFrameOfReference { X = 100, Y = 100, Ax = 0, Ay = 1 };
            public BannerlordAgents.Battle.BattleGround Ground { get; } = new BannerlordAgents.Battle.BattleGround();
            public int Looks;
            public BattleMoment Moment(bool full) => Look() ?? new BattleMoment { T = T, Own = { new BattleFormation { Name = "archers", Men = 80, Fallen = 12 }, new BattleFormation { Name = "infantry", Men = 300, Fallen = 30 } } };
            private BattleMoment Look() { Looks++; return null; }
            public List<string> Given { get; } = new List<string> { "archers" };
            public readonly Dictionary<string, int> Numbers = new Dictionary<string, int>();
            public IReadOnlyDictionary<string, int> Groups => Numbers;
            public readonly List<string> Became = new List<string>();
            public List<string> Since() { List<string> l = Became.ToList(); Became.Clear(); return l; }
            public string[] Keys { get; } = { "B", "P", "M", "C" };
            public readonly List<LieutenantWake> Wakes = new List<LieutenantWake>();
            public int Send(BattleWake w) { May("Send"); w.N = Wakes.Count + 1; Wakes.Add((LieutenantWake)w); return w.N; }
            public readonly Queue<BattleReply> Replies = new Queue<BattleReply>();
            public bool Answer(out BattleReply r) { May("Answer"); r = Replies.Count > 0 ? Replies.Dequeue() : null; return r != null; }
            public string Gone { get; set; }
            public readonly List<double> TakenAt = new List<double>();
            public MySideTaken Next = new MySideTaken();
            public MySideTaken Take(BattleAnswer a, double wordsAt) { TakenAt.Add(wordsAt); MySideTaken t = Next; Next = new MySideTaken(); return t; }
            public readonly List<string> Shown = new List<string>(), Wronged = new List<string>(), Stopped = new List<string>();
            public List<string> Mark(List<string> names) { Shown.Add(string.Join("+", names)); return new List<string>(); }
            public List<string> Marks { get; } = new List<string>();
            public string Wrong(string words, string spot, bool right) { Wronged.Add(words + "/" + spot + "/" + right); return "note-1"; }
            public void Stop(string why) => Stopped.Add(why);

            public void Answers(int n, string json) => Replies.Enqueue(new BattleReply { N = n, Ok = true, Raw = json, Answer = BattleAnswers.Read(json) });
            public void Refuses(int n, string why, bool last = false) => Replies.Enqueue(new BattleReply { N = n, Why = why, Last = last });
        }

        private const string Send = "\"orders\": [{\"formation\": \"archers\", \"do\": \"go\", \"at\": \"spot 2\"}]";

        /// <summary>
        /// Dec 25: I talk to my lieutenant in a battle. The talk alone, with a side that isn't one: none of my words is lost, an answer counts only when it answers all of them and comes in
        /// time, and I hear nothing I didn't ask for. The Tester's own checks of the entries stand in LieutenantBattleUnit.cs.
        /// </summary>
        private static void LieutenantBattleChecks()
        {
            var kept = new List<string>();
            var side = new MadeUpSide { There = false, Fight = false };
            var talk = new LieutenantBattleTalk(side, "HOW THE WAR STANDS", o => kept.Add(Json.Line(o))) { View = () => new[] { 100.0, 90, 1, 0 } };
            talk.Open();
            Check(side.Wakes.Count == 1 && side.Wakes[0].Kind == "opening" && side.Wakes[0].Asks == "nothing" && side.Wakes[0].War == "HOW THE WAR STANDS" && side.Wakes[0].About == side.About && side.Wakes[0].Said == null && side.Wakes[0].Level == "orders",
                  "in a battle: its conversation begins with the battle, and is told how the war stands and who fights");

            // before the field is there
            talk.Says("  archers to the hill  ");
            talk.Says("");
            talk.Says("and the riders behind them");
            Check(side.Wakes.Count == 1 && talk.Waiting && talk.Status.Contains("as soon as both armies stand") && kept.Count == 2 && kept[0].Contains("archers to the hill"), "in a battle: words written before the field is there wait, and are written down at once");
            side.There = true;
            talk.Tick(0.1);
            LieutenantWake w = side.Wakes.Last();
            Check(side.Wakes.Count == 2 && w.Kind == "words" && w.Asks == "answer" && w.Said == "and the riders behind them" && w.Earlier.SequenceEqual(new[] { "archers to the hill" }) && w.Fight == false && w.Given.SequenceEqual(new[] { "archers" })
                  && w.Moment != null && w.Ground != null && w.Frame != null, "in a battle: then they go together, the newest as my words now, the others beside them");
            Check(w.LookFrom.SequenceEqual(new[] { -10.0, 0 }) && w.LookTo.SequenceEqual(new[] { 0.0, 1 }), "in a battle: my words carry from where I look and which way, in the army's own metres (" + string.Join(" ", w.LookFrom.Concat(w.LookTo)) + ")");
            string line = Json.Line(w);
            Check(line.Contains("\"said\":\"and the riders behind them\"") && line.Contains("\"earlier\":[") && line.Contains("\"level\":\"orders\"") && line.Contains("\"look_from\":[") && !line.Contains("\"war\""), "in a battle: the wake is written with its own fields too");

            // the opening's answer asks nothing of me
            side.Answers(1, "{\"wake\": 1, \"say\": \"\"}");
            int lines = talk.Lines.Count;
            talk.Tick(0.1);
            Check(talk.Lines.Count == lines && talk.Waiting, "in a battle: what it answers to the opening is not shown");

            // an answer: shown, carried out with the time my words went out, and what came of it
            side.T = 5;
            side.Next = new MySideTaken { Any = true, Given = { "archers: go to spot 2" }, Refused = { "cavalry: not given, you ordered them yourself since." } };
            side.Answers(2, "{\"wake\": 2, \"say\": \"Archers to spot 2, the riders behind them.\", " + Send + ", \"mark\": [\"spot 2\"]}");
            talk.Tick(0.1);
            string shown = string.Join(" | ", talk.Shown.Select(l => l.Text));
            Check(shown == "Lieutenant: Archers to spot 2, the riders behind them. | Not done: cavalry: not given, you ordered them yourself since." && !talk.Waiting && talk.Status == "" && side.TakenAt.SequenceEqual(new[] { 0.0 }) && side.Shown.SequenceEqual(new[] { "spot 2" }),
                  "in a battle: the answer is one line on the screen, what couldn't be done another; the places it names are marked (" + shown + ")");
            Check(talk.Lines.Any(l => l.Text == "(Given: archers: go to spot 2.)" && !l.Chat), "in a battle: what was given stands in the box, small, and not in the chat");
            talk.Tick(9);
            bool still = talk.Shown.Count == 2;
            List<string> chat = talk.TakeShown().Select(LieutenantBattleTalk.InChat).ToList();
            Check(still && chat.SequenceEqual(new[] { "Lieutenant: Archers to spot 2, the riders behind them.", "Lieutenant: Not done: cavalry: not given, you ordered them yourself since." }) && talk.Shown.Count == 0 && talk.Recent.Count > 0,
                  "in a battle: each is said once in the game's chat, told apart by its beginning, and the box still has it (" + string.Join(" | ", chat) + ")");
            string Chat(string text) => LieutenantBattleTalk.InChat(new LieutenantBattleTalk.Line { Kind = "it", Text = text });
            Check(Chat("Lieutenant: One.\nTwo <b>.") == "Lieutenant: One. Two (b)." && Chat("Your lieutenant has stopped: x.") == "Your lieutenant has stopped: x." && Chat("(Still waiting for your lieutenant's answer.)") == "(Still waiting for your lieutenant's answer.)", "in a battle: a line for the chat is one line, and says once whose it is");
            string cut = Chat("Lieutenant: " + new string('a', 400));
            Check(cut.EndsWith("a... (Enter shows the rest)") && cut.Length == LieutenantBattleTalk.MostInChat + 26, "in a battle: a long one is cut there, and says where the rest is (" + cut.Length + ")");

            // I write again before the answer is there
            side.T = 20;
            talk.Says("infantry hold");
            talk.Tick(0);
            side.T = 24;
            side.Became.Add("archers: at spot 2");
            talk.Says("no, infantry back 20 metres");
            talk.Tick(0);
            w = side.Wakes.Last();
            Check(side.Wakes.Count == 4 && w.Said == "no, infantry back 20 metres" && w.Earlier.SequenceEqual(new[] { "infantry hold" }) && w.Last.Contains("archers: at spot 2"), "in a battle: newer words go out at once, with those not answered yet beside them");
            side.Answers(3, "{\"wake\": 3, \"say\": \"Infantry holds.\", " + Send + "}");
            talk.Tick(0.1);
            bool passed = talk.Waiting && side.TakenAt.Count == 1 && !talk.Lines.Any(l => l.Text.Contains("Infantry holds"));
            side.Refuses(3, "overtaken");
            talk.Tick(0.1);
            passed = passed && talk.Waiting && !talk.Lines.Any(l => l.Text.StartsWith("No answer"));
            side.T = 30;
            side.Answers(4, "{\"wake\": 4, \"say\": \"Infantry goes back 20 metres.\", " + Send + "}");
            talk.Tick(0.1);
            Check(passed && !talk.Waiting && side.TakenAt.SequenceEqual(new[] { 0.0, 20 }), "in a battle: an answer to the older words alone counts for nothing; that to both does, and my hand is newer than it from the older words on (" + string.Join(" ", side.TakenAt) + ")");

            // my words wait for the battle's next frame, for the box's own comes while the game moves its men
            int waits = side.Wakes.Count, looked = side.Looks;
            talk.Says("riders ready");
            bool untouched = side.Wakes.Count == waits && side.Looks == looked && talk.Status.Contains("thinking") && talk.Lines.Last().Text == "You: riders ready";
            side.Marks.Add("spot 2 at [40, -10]: 9 m higher");
            talk.Tick(0);
            Check(untouched && side.Wakes.Count == waits + 1 && side.Looks == looked + 1 && side.Wakes.Last().Marks.SequenceEqual(side.Marks), "in a battle: my words are written down and shown at once, and go out with the battle's next frame, when its men may be looked at; what is marked goes with them");
            side.Answers(side.Wakes.Count, "{\"wake\": 5, \"say\": \"They stand ready.\"}");
            talk.Tick(0.1);

            // too late by the battle's own time
            side.T = 100;
            talk.Says("riders at their archers");
            talk.Tick(0);
            side.T = 161;
            side.Answers(6, "{\"wake\": 6, \"say\": \"The riders charge.\", " + Send + "}");
            talk.Tick(20);
            Check(side.TakenAt.Count == 2 && talk.Lines.Any(l => l.Text == "Lieutenant: The riders charge." && l.Chat) && talk.Lines.Any(l => l.Kind == "told" && l.Text.StartsWith("That took 61 seconds of the battle, so nothing of it was carried out.")),
                  "in a battle: an answer after more than a minute of battle is shown and not carried out");
            talk.Says("where are the riders?");
            talk.Tick(0);
            Check(side.Wakes.Last().Last.Any(l => l.Contains("nothing of it was carried out")), "in a battle: and it is told so itself");
            side.T = 230;
            side.Answers(7, "{\"wake\": 7, \"say\": \"At the wood on your left.\"}");
            talk.Tick(20);
            Check(talk.Lines.Last().Text == "Lieutenant: At the wood on your left." && side.TakenAt.Count == 2, "in a battle: a late answer that orders nothing is just an answer");

            // no answer
            talk.Says("shoot at will");
            talk.Tick(0);
            talk.Tick(19);
            talk.TakeShown();
            bool quiet = talk.Status.Contains("thinking") && !talk.Shown.Any(l => l.Text.Contains("Still waiting"));
            talk.Tick(2);
            Check(quiet && talk.Status.StartsWith("Still waiting for your lieutenant, 21 seconds") && talk.Shown.Any(l => l.Text.Contains("Still waiting")), "in a battle: after twenty seconds it says that it still waits (" + talk.Status + ")");
            side.Refuses(8, "nothing came for 45 s");
            talk.Tick(0.1);
            Check(!talk.Waiting && talk.Shown.Any(l => l.Kind == "told" && l.Text == "No answer to \"shoot at will\": nothing came for 45 s. Your men keep the orders they have."), "in a battle: words that get no answer are named, with the reason");
            talk.Says("and now?");
            talk.Tick(0);
            Check(side.Wakes.Last().Earlier == null && side.Wakes.Last().Last.Any(l => l.Contains("\"shoot at will\" got no answer")), "in a battle: they don't come back as an order later, but it knows of them");
            side.Gone = "the battle room doesn't start";
            talk.Tick(0.1);
            Check(!talk.Waiting && talk.Lines.Last().Text.Contains("the battle room doesn't start"), "in a battle: a program that is gone is told at once, not waited for");
            int sent = side.Wakes.Count;
            talk.Says("hello?");
            talk.Tick(0);
            Check(side.Wakes.Count == sent && talk.Lines.Last().Text.StartsWith("No answer to \"hello?\""), "in a battle: and nothing more is sent to it");
            side.Gone = null;

            // what else an answer can hold
            talk.Says("There is a tree in the way at spot 2. I never charge first. Send Boromir to Cair Andros.");
            talk.Tick(0);
            side.Next = new MySideTaken { Any = true, Given = { "archers: yours again" } };
            side.Answers(side.Wakes.Count, "{\"wake\": 9, \"say\": \"Kept, and the word on Boromir waits for the map.\", \"mark\": [], \"wrong\": {\"words\": \"a tree in the way\", \"spot\": \"spot 2\"}, \"note\": \"I never charge first\", \"war\": [\"send Boromir to Cair Andros\", \"give him 500 gold\"]}");
            talk.Tick(0.1);
            Check(side.Wronged.SequenceEqual(new[] { "a tree in the way/spot 2/False" }) && side.Shown.Last() == "" && talk.Notes.SequenceEqual(new[] { "I never charge first" }), "in a battle: marks go, a wrong tool is kept, and how I like my battles fought is noted");
            Check(talk.War.Count == 1 && talk.War[0] == "There is a tree in the way at spot 2. I never charge first. Send Boromir to Cair Andros.", "in a battle: what I say about the war goes on as the whole message I wrote, once, whatever piece of it was picked out (" + string.Join(" | ", talk.War) + ")");

            // what the tools tell me
            int screen = talk.Shown.Count;
            talk.Tell(new MyTold { Kind = "hand", Text = "archers are yours again", Formation = "archers" });
            bool hand = talk.Shown.Count == screen && talk.Lines.Last().Text == "(archers are yours again.)";
            talk.Tick(30);
            talk.TakeShown();
            talk.Tell(new MyTold { Kind = "broken", Text = "The archers were driven off spot 2." });
            talk.Tell(new MyTold { Kind = "asked", Text = "Their riders are close to the archers." });
            talk.Tell(new MyTold { Kind = "refused", Text = "infantry: there is no ground there" });
            Check(hand && string.Join(" | ", talk.Shown.Select(l => l.Text)) == "The archers were driven off spot 2. | Their riders are close to the archers. | Not done: infantry: there is no ground there", "in a battle: I hear what broke down, what I asked for and what couldn't be given; that I took a formation back myself stands only in the box");

            // Dec 27: what became of its orders isn't lost with a message that newer words overtake or that nobody answers, and the report names only words without an answer
            var twice = new MadeUpSide();
            var quick = new LieutenantBattleTalk(twice, "war");
            quick.Open();
            twice.Became.Add("infantry can't get to the left wall");
            quick.Says("and now?");
            quick.Tick(0);
            quick.Says("archers to the hill");
            quick.Tick(0);
            bool overtaken = twice.Wakes.Last().Last.Count(l => l.Contains("can't get to the left wall")) == 1;
            twice.Refuses(3, "nothing came for 45 s");
            quick.Tick(0.1);
            quick.Says("archers to the hill");
            quick.Tick(0);
            List<string> known = twice.Wakes.Last().Last;
            Check(overtaken && known.Count(l => l.Contains("can't get to the left wall")) == 1 && known[0].Contains("can't get to the left wall") && known.Count(l => l.Contains("got no answer")) == 2, "in a battle: what became of its orders goes along until a message is answered (" + string.Join(" | ", known) + ")");
            twice.Answers(4, "{\"wake\": 4, \"say\": \"They go.\"}");
            quick.Tick(0.1);
            quick.Says("good");
            quick.Tick(0);
            string told2 = quick.Report("won", false, null);
            Check(twice.Wakes.Last().Last.Count == 0 && quick.Talked.Count(x => x.Why != null) == 2 && quick.Talked[2].It == "They go." && told2.Contains("you said \"They go.\""), "in a battle: the same words said twice, once without an answer and once with one: the report tells them apart (" + told2.Replace("\n", " ") + ")");
            twice = new MadeUpSide();
            quick = new LieutenantBattleTalk(twice, "war");
            quick.Open();
            quick.Says("one"); quick.Tick(0);
            twice.T = 50; quick.Says("two"); quick.Tick(0);
            twice.T = 70; quick.Says("three"); quick.Tick(0);
            twice.Answers(4, "{\"wake\": 4, \"say\": \"Yes.\", " + Send + "}");
            quick.Tick(0.1);
            Check(twice.TakenAt.SequenceEqual(new[] { 50.0 }) && quick.Lines.Count(l => l.Text.StartsWith("No answer to")) == 1, "in a battle: words given up as too old don't make the newer ones older than an order of my hand (" + string.Join(", ", twice.TakenAt) + ")");

            // oldest first, always: else it takes the old state for the new one
            twice = new MadeUpSide();
            quick = new LieutenantBattleTalk(twice, "war");
            quick.Open();
            twice.Became.Add("event 1: can't get to the left wall");
            quick.Says("one"); quick.Tick(0);
            twice.Refuses(2, "nothing came for 45 s");
            quick.Tick(0.1);
            twice.Became.Add("event 2: got there after all");
            quick.Says("two"); quick.Tick(0);
            string order1 = string.Join(" | ", twice.Wakes.Last().Last.Select(l => l.Substring(0, Math.Min(12, l.Length))));
            twice.T = 50; twice.Became.Add("event 3");
            quick.Says("three"); quick.Tick(0);
            twice.T = 70; twice.Became.Add("event 4");
            quick.Says("four"); quick.Tick(0);
            string order2 = string.Join(" | ", twice.Wakes.Last().Last.Select(l => l.Substring(0, Math.Min(12, l.Length))));
            Check(order1 == "event 1: can | my words \"on | event 2: got" && order2 == "event 1: can | my words \"on | event 2: got | event 3 | event 4 | my words \"tw", "in a battle: what became of its orders reaches it oldest first, also when a message before was given up (" + order1 + " / " + order2 + ")");

            // since 0.40.0 with my numbers: the storm of Dale, in which my groups 4 and 6 were taken for 2 and 6
            side.Numbers["archers"] = 4; side.Numbers["archers 3"] = 6;
            talk.Tick(30);
            talk.TakeShown();
            talk.Tell(new MyTold { Kind = "stuck", Text = "archers 3 can't get to the yard: they get no nearer. 170 men, nobody fell.", Formation = "archers 3" });
            talk.Tell(new MyTold { Kind = "asked", Text = "archers calls: the archers are back at spot 4", Formation = "archers" });
            Check(string.Join(" | ", talk.Shown.Select(l => l.Text)) == "group 6 (archers 3) can't get to the yard: they get no nearer. 170 men, nobody fell. | group 4 (archers) calls: the archers are back at spot 4"
                  && talk.Told.Any(x => x.Contains("archers 3 can't get")) && !talk.Told.Any(x => x.Contains("group 6")), "in a battle: what code tells me names my formations by my numbers, what the lieutenant wrote stays as it wrote it, and its report keeps the tables' names (" + string.Join(" | ", talk.Shown.Select(l => l.Text)) + ")");
            side.Numbers.Clear();

            // it stops: an answer that had come counts, words that wait are named once, and new ones are told so at once
            var there = new MadeUpSide();
            var stops = new LieutenantBattleTalk(there, "", o => { });
            stops.Open();
            stops.Says("archers to the hill");
            stops.Tick(0.1);
            string more = stops.Stops("the Claude plan is used up.");
            stops.StopLine("Your lieutenant has stopped. " + more);
            there.Refuses(2, "the Claude plan is used up", true);
            stops.Tick(0.1);
            int toldOf = stops.Lines.Count(l => l.Kind == "told"), went = there.Wakes.Count;
            stops.Says("and the riders?");
            stops.Tick(0.1);
            Check(more == "Your words \"archers to the hill\" got no answer." && toldOf == 1 && !stops.Waiting && there.Wakes.Count == went && stops.Lines.Last().Text.Contains("your lieutenant has stopped (the Claude plan is used up)") && new LieutenantBattleTalk(there, "", o => { }).Stops("x") == null,
                  "in a battle: when it has stopped I read it once, with my words that got no answer, and new words of mine are told so at once and not sent (" + string.Join(" | ", stops.Lines.Select(l => l.Text)) + ")");

            // as the battle room really writes it: the refusal, or a last good answer, lies there already when the stop is told
            there = new MadeUpSide();
            stops = new LieutenantBattleTalk(there, "", o => { });
            stops.Open();
            stops.Says("archers to the hill");
            stops.Tick(0.1);
            stops.Says("no, to the wood");
            stops.Tick(0.1);
            there.Refuses(2, "overtaken");
            there.Refuses(3, "the Claude plan is used up", true);
            more = stops.Stops("the Claude plan is used up");
            Check(more == "Your words \"archers to the hill\" and \"no, to the wood\" got no answer." && !stops.Lines.Any(l => l.Kind == "told") && !stops.Waiting, "in a battle: a refusal that comes with the stop says nothing of its own, and all my words that waited are named (" + more + ")");
            there = new MadeUpSide();
            stops = new LieutenantBattleTalk(there, "", o => { });
            stops.Open();
            stops.Says("archers to the hill");
            stops.Tick(0.1);
            there.Next = new MySideTaken { Any = true, Given = { "archers: go to spot 2" } };
            there.Answers(2, "{\"wake\": 2, \"say\": \"Archers go up.\", " + Send + "}");
            Check(stops.Stops("the Claude plan is used up") == null && there.TakenAt.Count == 1 && stops.Lines.Any(l => l.Text == "Lieutenant: Archers go up."), "in a battle: a last answer that came with the stop is still carried out");

            // the end
            talk.Says("one more thing");
            talk.Close();
            sent = side.Wakes.Count;
            talk.Says("too late");
            talk.Tick(1);
            string report = talk.Report("won", false, side.Moment(false));
            Check(side.Wakes.Count == sent && report.Contains("Osgiliath") && report.Contains("How it ended: won. Fallen of ours by the end: 42.") && report.Contains("\"riders at their archers\": you said \"The riders charge.\"; not done: nothing was carried out")
                  && report.Contains("\"one more thing\": no answer (the battle ended first)") && report.Contains("I never charge first") && report.Contains("Gothmog") && !report.Contains("Boromir to Cair Andros\": you"), "in a battle: its report says how it ended, what I said and what came of it (" + report + ")");
            Check(new LieutenantBattleTalk(side, "").Report("lost", false, null) == null, "in a battle: one in which I said nothing leaves no report");

            // on the map: words of a battle are no yes to a proposal that waited there
            JArray Of(string x) => JArray.Parse("[{\"do\": \"" + x + "\"}]");
            string Gate(Dictionary<int, bool> battle, int n, bool waits2, bool carry, bool drop, string gives, string proposes)
            {
                JArray orders = gives != null ? Of(gives) : null, propose = proposes != null ? Of(proposes) : null;
                bool drops = LieutenantRules.InBattle(battle, n, waits2, 0, ref carry, drop, ref orders, ref propose, out bool held);
                string All(JArray a) => a == null ? "-" : string.Join("+", a.Select(o => (string)o["do"]));
                return (carry ? "carry " : "") + (drops ? "drop " : "") + All(orders) + "/" + All(propose) + (held ? " held" : "");
            }
            Dictionary<int, bool> Battle(bool waited) => new Dictionary<int, bool> { [7] = waited };
            string free = Gate(Battle(false), 7, false, true, false, "guard", null), waited7 = Gate(Battle(true), 7, false, true, false, "guard", "raid"), now7 = Gate(Battle(false), 7, true, true, false, "guard", null), drop7 = Gate(Battle(true), 7, true, false, true, null, null), typed = Gate(Battle(true), 8, true, true, true, "guard", null);
            Check(free == "carry guard/-" && waited7 == "-/guard+raid held" && now7 == "-/guard held" && drop7 == "-/-" && typed == "carry drop guard/-", "battles: what I wrote in one is given when no proposal waited on the map; else it waits with it for my yes, and takes none back; words typed on the map are as ever (" + string.Join(" | ", free, waited7, now7, drop7, typed) + ")");

            // the last answer of the battle
            var other = new MadeUpSide();
            var second = new LieutenantBattleTalk(other, "");
            second.Open();
            other.Refuses(1, "the usage limit of the Claude subscription is reached", true);
            second.Tick(0.1);
            bool silent = second.Lines.Count == 0;
            second.Says("archers forward");
            second.Tick(0);
            Check(silent && other.Wakes.Count == 1 && second.Lines.Last().Text == "No answer to \"archers forward\": the usage limit of the Claude subscription is reached. Your men keep the orders they have.", "in a battle: when no answer can come any more I hear so as I write, not before");
            other = new MadeUpSide { Level = MyLevel.Talk };
            second = new LieutenantBattleTalk(other, "");
            second.Says("where could they stand?");
            second.Tick(0);
            Check(other.Wakes[0].Level == "talk", "in a battle: it is told when it gives no orders in it");
            second.Says("x");
            second.Tick(0);
            second.Tick(301);
            Check(!second.Waiting && second.Lines.Last().Text.Contains("nothing came for 5 minutes"), "in a battle: it never waits without end");
            other.T = 10;
            second.Says("a");
            second.Tick(0);
            other.T = 75;
            second.Says("b");
            second.Tick(0);
            Check(other.Wakes.Last().Earlier == null && second.Lines.Any(l => l.Text.StartsWith("No answer to \"a\": none came in time")), "in a battle: words that have waited too long don't go along with newer ones, and I hear so");
        }
    }
}
