using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Serialization;
using System.Threading;
using BannerlordAgents;
using BannerlordAgents.Battle;
using Newtonsoft.Json.Linq;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using Line = BannerlordAgents.LieutenantBattleTalk.Line;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// When my lieutenant may count as silent for the rest of a battle, and when not (ontology/contracts/lieutenant-battle.md, 1, and battle-lieutenant.md). After any normal answer it goes on hearing me: what I type next is sent,
        /// once, and gets its answer. When its program really is gone I am told once, none of my words vanishes without a line, and its formations keep their orders. Written from the entries and the contracts alone; each check begins
        /// with the id of the entry it tests, or with "contract". My side of the battle and the program that answers are made up here. The last group shows that the checks notice a fault: they are run on lieutenants of my own making,
        /// each with one fault built in.
        /// </summary>
        private static void LieutenantAnswersTests(string root)
        {
            CultureInfo was = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("de-DE");
                var bench = new LieutenantAnswers(s => new LieutenantAnswers.TheTalk(s), Check);
                foreach (Action part in bench.Parts) bench.Try(part);
                bench.Try(() => bench.Files(Path.Combine(root, "lieutenant-answers", "files")));
                LieutenantAnswers.Bite(Path.Combine(root, "lieutenant-answers", "bite"), Check);
            }
            finally { CultureInfo.CurrentCulture = was; }
            // the same through the box I type in, on the game's own battle type: in a domain of its own that finds the game's DLLs in the install (read only, no game started)
            AppDomain own = AppDomain.CreateDomain("my lieutenant goes on hearing me", null, AppDomain.CurrentDomain.SetupInformation);
            try
            {
                var box = (LieutenantAnswersBox)own.CreateInstanceAndUnwrap(typeof(LieutenantAnswersBox).Assembly.FullName, typeof(LieutenantAnswersBox).FullName);
                foreach (string line in box.Run()) Check(line[0] == '+', line.Substring(1));
            }
            finally { AppDomain.Unload(own); }
        }
    }

    /// <summary>My side of a battle that isn't one. Orders for my guards are refused, all others are given; of each that was given the "why" is kept, so that it can be told whose it was.</summary>
    internal sealed class AnswersSide : IMySide
    {
        public readonly List<LieutenantWake> Sent = new List<LieutenantWake>();
        public readonly Queue<BattleReply> Replies = new Queue<BattleReply>();
        public readonly List<(string why, int newest)> Carried = new List<(string, int)>();   // newest: the number of the newest message as it was given
        public readonly List<string> Stops = new List<string>();
        public int Marked;
        public double Clock = 100, AtOld = 60;
        public bool IsThere = true, Fights = true, IsOver;
        public MyLevel At = MyLevel.Orders;
        public string IsGone;
        public Action<LieutenantWake> Out;       // whoever else wants to see what goes out
        public Func<BattleReply> In;             // answers from somewhere else than Replies

        public MyLevel Level => At;
        public double Pace => 0.25;
        public double Old => AtOld;
        public bool There => IsThere;
        public bool Fight => Fights;
        public bool Over => IsOver;
        public double T => Clock;
        public BattleAbout About { get; } = new BattleAbout { Kind = "field battle", Side = "attacker", Realm = "Gondor" };
        public BattleFrameOfReference Frame => IsThere ? new BattleFrameOfReference { X = 100, Y = 200, Ax = 0, Ay = 1 } : null;
        public BannerlordAgents.Battle.BattleGround Ground => IsThere ? new BannerlordAgents.Battle.BattleGround { Scene = "made_up" } : null;
        public BattleMoment Moment(bool full) => new BattleMoment { T = Clock, Own = new List<BattleFormation>(), Theirs = new List<BattleFormation>() };
        public List<string> Given => new List<string> { "archers" };
        public List<string> Since() => new List<string>();
        public List<string> Marks => new List<string>();
        public IReadOnlyDictionary<string, int> Groups { get; } = new Dictionary<string, int>();
        public string[] Keys { get; } = { "B", "P", "M", "C" };
        public string Gone => IsGone;
        public int Send(BattleWake w) { w.N = Sent.Count + 1; w.Battle = "20261227-120000"; Sent.Add((LieutenantWake)w); Out?.Invoke((LieutenantWake)w); return w.N; }
        public bool Answer(out BattleReply r) { r = In != null ? In() : Replies.Count > 0 ? Replies.Dequeue() : null; return r != null; }
        public MySideTaken Take(BattleAnswer a, double wordsAt)
        {
            var t = new MySideTaken { Given = new List<string>(), Refused = new List<string>() };
            foreach (string f in a?.Faults ?? new List<string>()) t.Refused.Add(f);
            foreach (BattleOrder o in a?.Orders ?? new List<BattleOrder>())
                if (At != MyLevel.Orders) t.Refused.Add(o.Formation + ": not given, in this battle it gives no orders");
                else if (o.Formation == "guards") t.Refused.Add("guards: not given, your words didn't name them");
                else { Carried.Add((o.Why ?? "?", Sent.Count)); t.Given.Add(o.Formation + ": " + o.Do); }
            t.Any = t.Given.Count > 0;
            return t;
        }
        public List<string> Mark(List<string> names) { Marked++; return new List<string>(); }
        public string Wrong(string words, string spot, bool right) => "note-1";
        public void Stop(string why) => Stops.Add(why);
        public int LastN => Sent.Count;
        public int Gave(string why) => Carried.Count(c => c.why == why);
    }

    /// <summary>One way a normal answer can look. In its text # stands for what it says, and ' for ".</summary>
    internal sealed class NormalAnswer
    {
        public string Name, Text;
        public bool Speaks = true;   // it has a line of its own for me
        public bool Moves;           // something in it is carried out
        public BattleReply Reply(int n, string says, bool last)
        {
            if (Text == null) return new BattleReply { N = n, Ok = true, Seconds = 8, Last = last };
            string json = Text.Replace("@", n.ToString(CultureInfo.InvariantCulture)).Replace("#", says).Replace('\'', '"');
            return new BattleReply { N = n, Ok = true, Seconds = 8, Raw = json, Answer = BattleAnswers.Read(json, mine: true), Last = last };
        }

        public static readonly NormalAnswer[] All =
        {
            new NormalAnswer { Name = "one line and no order", Text = "{'wake': @, 'say': '#'}" },
            new NormalAnswer { Name = "orders, all of them given", Text = "{'wake': @, 'say': '#', 'orders': [{'formation': 'archers', 'do': 'stop', 'why': '#'}]}", Moves = true },
            new NormalAnswer { Name = "orders, one given and one refused", Text = "{'wake': @, 'say': '#', 'orders': [{'formation': 'archers', 'do': 'stop', 'why': '#'}, {'formation': 'guards', 'do': 'charge', 'why': '#'}]}", Moves = true },
            new NormalAnswer { Name = "orders, all of them refused", Text = "{'wake': @, 'say': '#', 'orders': [{'formation': 'guards', 'do': 'charge', 'why': '#'}]}" },
            new NormalAnswer { Name = "orders that can't be read", Text = "{'wake': @, 'say': '#', 'orders': [{'formation': 'archers', 'do': 'dance'}, 5, 'x']}" },
            new NormalAnswer { Name = "an empty \"say\" and nothing else", Text = "{'wake': @, 'say': ''}", Speaks = false },
            new NormalAnswer { Name = "an empty \"say\" and an order", Text = "{'wake': @, 'say': '', 'orders': [{'formation': 'archers', 'do': 'stop', 'why': '#'}]}", Speaks = false, Moves = true },
            new NormalAnswer { Name = "an empty \"say\" and an order that is refused", Text = "{'wake': @, 'say': '', 'orders': [{'formation': 'guards', 'do': 'charge', 'why': '#'}]}", Speaks = false },
            new NormalAnswer { Name = "no \"say\" at all", Text = "{'wake': @}", Speaks = false },
            new NormalAnswer { Name = "a \"say\" that is null", Text = "{'wake': @, 'say': null}", Speaks = false },
            new NormalAnswer { Name = "places marked on the field", Text = "{'wake': @, 'say': '#', 'mark': ['spot 1', 'spot 2']}" },
            new NormalAnswer { Name = "a note, words about the war and a wrong tool", Text = "{'wake': @, 'say': '#', 'note': ['He likes hills.'], 'war': 'x', 'wrong': {'words': 'a tree', 'spot': 'spot 1', 'right': false}}" },
            new NormalAnswer { Name = "words that sound like an end", Text = "{'wake': @, 'say': '#. Your lieutenant has stopped: no answer comes any more in this battle.'}" },
            new NormalAnswer { Name = "a field \"last\" of its own", Text = "{'wake': @, 'say': '#', 'last': true}" },
            new NormalAnswer { Name = "nothing in it at all", Text = null, Speaks = false },
            new NormalAnswer { Name = "a list where an answer should be", Text = "[]", Speaks = false },
        };
        public static NormalAnswer Plain => All[0];
        public static NormalAnswer Ordering => All[1];
    }

    /// <summary>What the checks need of a talk: the real one, or one of my own making.</summary>
    internal interface IAnswersTalk
    {
        void Open(); void Says(string words); void Tick(double dt); void Tell(MyTold what);
        string Stops(string why); void StopLine(string line);   // no further answer comes: it gives what is to be said of my words that waited; and the line then said to me
        bool Waiting { get; }
        string Status { get; }
        List<Line> Lines { get; }
    }

    internal sealed class LieutenantAnswers
    {
        internal sealed class TheTalk : IAnswersTalk
        {
            private readonly LieutenantBattleTalk _t;
            public TheTalk(IMySide side) { _t = new LieutenantBattleTalk(side, "The war stands well."); }
            public void Open() => _t.Open();
            public void Says(string words) => _t.Says(words);
            public void Tick(double dt) => _t.Tick(dt);
            public void Tell(MyTold what) => _t.Tell(what);
            public string Stops(string why) => _t.Stops(why);
            public void StopLine(string line) => _t.StopLine(line);
            public bool Waiting => _t.Waiting;
            public string Status => _t.Status;
            public List<Line> Lines => _t.Lines;
        }

        private readonly Func<IMySide, IAnswersTalk> _talk;
        private readonly Action<bool, string> _check;
        public LieutenantAnswers(Func<IMySide, IAnswersTalk> talk, Action<bool, string> check) { _talk = talk; _check = check; }
        public Action[] Parts => new Action[] { AfterTheOpening, OpeningOnItsWay, AfterAnAnswer, SomethingToRead, Late, GivenUp, Together, NoAnswerThisTime, WhatCodeTells, OddWords, AllBattleLong, OnlyTalk, StoppedForGood, StopIsTold, ProgramGone, ProgramBack, LastAnswerBeside, NextBattle, ByChance };
        public void Try(Action part)
        {
            try { part(); }
            catch (Exception e) { _check(false, "contract: " + part.Method.Name + " ran to its end without an exception (" + e.GetType().Name + ": " + e.Message + " " + (e.StackTrace ?? "").Split('\n').FirstOrDefault()?.Trim() + ")"); }
        }

        // ---------- one battle ----------

        private static string Tail(IEnumerable<Line> lines, int most = 3) { var l = lines.ToList(); return l.Count == 0 ? "no line" : string.Join(" / ", l.Skip(Math.Max(0, l.Count - most)).Select(x => x.Kind + ": " + x.Text)); }
        private static bool Has(Line l, string words) => l.Text != null && l.Text.IndexOf(words, StringComparison.OrdinalIgnoreCase) >= 0;

        private sealed class Battle
        {
            public readonly AnswersSide S;
            public readonly IAnswersTalk T;
            public readonly Dictionary<int, int> LinesAt = new Dictionary<int, int>();                   // how many lines there were as this message went out
            public readonly Dictionary<int, List<string>> Said = new Dictionary<int, List<string>>();   // what was answered to it
            public readonly List<string> Log = new List<string>();   // what happened, in few words, for a failure that explains itself
            private int _words, _answers;

            public Battle(LieutenantAnswers of, AnswersSide side = null)
            {
                S = side ?? new AnswersSide();
                Action<LieutenantWake> also = S.Out;
                S.Out = w => { LinesAt[w.N] = T == null ? 0 : T.Lines.Count; Log.Add("message " + w.N + " goes out" + (w.Said == null ? "" : " with " + Short(w.Said) + (w.Earlier == null ? "" : " and earlier " + string.Join(", ", w.Earlier)))); also?.Invoke(w); };
                T = of._talk(S);
                T.Open();
            }

            /// <summary>Time passes: seconds by the clock on the wall, and the battle's own at so much of it.</summary>
            public void Pass(double seconds, double pace = 1, double step = 0.1) { Log.Add(seconds.ToString("0.#", CultureInfo.InvariantCulture) + " s pass" + (pace == 1 ? "" : " at " + pace.ToString(CultureInfo.InvariantCulture))); for (double x = 0; x < seconds - 1e-9; x += step) { S.Clock += step * pace; T.Tick(step); } }
            public string NewWords() => "word " + (++_words).ToString("000", CultureInfo.InvariantCulture);
            /// <summary>I press Enter: the words go out with the battle's next frame.</summary>
            public string Say(string words = null) { words = words ?? NewWords(); Type(words); T.Tick(0.001); return words; }
            /// <summary>The same, and the battle's next frame hasn't come yet.</summary>
            public void Type(string words) { Log.Add("I type " + Short(words)); T.Says(words); }
            public string Answer(NormalAnswer how, int n, bool last = false)
            {
                string says = "reply " + (++_answers).ToString("000", CultureInfo.InvariantCulture);
                if (!Said.TryGetValue(n, out List<string> l)) Said[n] = l = new List<string>();
                l.Add(says);
                Log.Add(says + " to message " + n + " lies there");
                S.Replies.Enqueue(how.Reply(n, says, last));
                return says;
            }
            public void Refuse(int n, string why, bool last = false) { Log.Add("message " + n + " is refused: " + why + (last ? ", the last" : "")); S.Replies.Enqueue(new BattleReply { N = n, Ok = false, Why = why, Last = last }); }
            public bool Shows(string says) => T.Lines.Any(l => l.Kind != "me" && Has(l, says));

            /// <summary>I type something: it has to go out at once, alone and only once. Null when it did, else what went wrong. alone: false when older words may go with it.</summary>
            public string Goes(out string words, bool alone = true, string say = null)
            {
                int before = S.Sent.Count;
                words = Say(say);
                Pass(1);
                string w = words;
                int more = S.Sent.Count - before;
                if (more != 1) return "\"" + Short(w) + "\" was sent " + more + " times; " + Tail(T.Lines);
                LieutenantWake wake = S.Sent[before];
                if (wake.Kind != "words" || wake.Asks != "answer" || wake.Said != w.Trim()) return "what went out was " + wake.Kind + ", " + wake.Asks + ", \"" + Short(wake.Said) + "\"";
                if (alone && wake.Earlier != null && wake.Earlier.Count > 0) return "with it went once more " + string.Join(", ", wake.Earlier);
                return null;
            }

            /// <summary>And it is answered as a message is, with a line and an order. Null when I read the line, the order was given and nothing waits any more.</summary>
            public string Gets()
            {
                int sent = S.Sent.Count, n = S.LastN;
                string says = Answer(NormalAnswer.Ordering, n);
                Pass(1);
                bool order = S.At == MyLevel.Orders;
                if (!T.Lines.Any(l => l.Kind == "it" && Has(l, says))) return "its answer isn't shown; " + Tail(T.Lines);
                if (S.Gave(says) != (order ? 1 : 0)) return "its order was given " + S.Gave(says) + " times; " + Tail(T.Lines);
                if (T.Waiting || !string.IsNullOrEmpty(T.Status)) return "it still counts as awaited (status \"" + T.Status + "\")";
                return S.Sent.Count == sent ? null : (S.Sent.Count - sent) + " more messages went out by themselves";
            }

            /// <summary>Several messages one after the other, each sent and answered.</summary>
            public void Hears(out string notSent, out string notAnswered, int messages = 3)
            {
                notSent = notAnswered = null;
                for (int i = 0; i < messages && notSent == null && notAnswered == null; i++)
                {
                    notSent = Goes(out _);
                    notAnswered = notSent != null ? "it was never sent" : Gets();
                }
            }

            /// <summary>No answer can come any more: what I type isn't sent, and gets one line at once that says why. Null when it is so with each message.</summary>
            public string Deaf(string reason, int messages = 5)
            {
                for (int i = 0; i < messages; i++)
                {
                    int sent = S.Sent.Count, lines = T.Lines.Count;
                    string w = Say();
                    Pass(1);
                    List<Line> since = T.Lines.Skip(lines).Where(l => l.Kind != "me").ToList();
                    if (S.Sent.Count != sent) return "message " + (i + 1) + ", \"" + w + "\", was sent all the same";
                    if (since.Count(l => Has(l, reason)) != 1 || since.Count != 1) return "message " + (i + 1) + ", \"" + w + "\", got " + since.Count + " lines, " + since.Count(l => Has(l, reason)) + " of them with the reason: " + Tail(since);
                    if (T.Waiting || !string.IsNullOrEmpty(T.Status)) return "message " + (i + 1) + " goes on waiting (status \"" + T.Status + "\")";
                }
                return null;
            }
        }
        private static string Short(string s) => s == null ? "null" : s.Length <= 60 ? s : s.Substring(0, 60) + "...";
        private static string Ok(string wrong) => wrong ?? "so it is";

        /// <summary>The two that count: what I type afterwards is sent, once; and it gets its answer.</summary>
        private void GoesOn(Battle b, string after, string id = "battle-lieutenant.words-answered", int messages = 3)
        {
            b.Hears(out string notSent, out string notAnswered, messages);
            _check(notSent == null, id + ": " + after + ": what I type next is sent, once (" + Ok(notSent) + ")");
            _check(notAnswered == null, id + ": " + after + ": and it gets its answer (" + Ok(notAnswered) + ")");
        }

        // ---------- it goes on hearing me ----------

        /// <summary>The conversation begins while the battle loads, and asks nothing. Whatever it answers to that, it is there when I speak to it.</summary>
        private void AfterTheOpening()
        {
            foreach (NormalAnswer how in NormalAnswer.All)
                foreach (bool last in new[] { false, true })
                {
                    var b = new Battle(this, new AnswersSide { IsThere = false, Fights = false });
                    b.Pass(5);
                    b.Answer(how, 1, last);
                    b.Pass(5);
                    b.S.IsThere = true;
                    b.Pass(2);
                    GoesOn(b, "it answered the opening with " + how.Name + (last ? ", marked as the last one" : ""));
                }
        }

        private void OpeningOnItsWay()
        {
            // no answer to the opening yet, and it comes only after my words
            var b = new Battle(this);
            string e = b.Goes(out _);
            b.Answer(NormalAnswer.Plain, 1);
            b.Pass(1);
            _check(e == null && b.T.Waiting, "battle-lieutenant.words-answered: its answer to the opening comes after my first words went out: they still wait for their own (" + Ok(e) + "; " + (b.T.Waiting ? "they wait" : "nothing waits") + ")");
            string got = e ?? b.Gets();
            _check(got == null, "battle-lieutenant.words-answered: and get it (" + Ok(got) + ")");
            GoesOn(b, "its answer to the opening came after my first words");
            // words that come while the opening is still being answered stop it
            b = new Battle(this);
            e = b.Goes(out _);
            b.Refuse(1, "overtaken");
            b.Pass(1);
            _check(e == null && b.T.Waiting && b.T.Lines.All(l => l.Kind == "me"), "battle-lieutenant.newer-words: my first words stop its answer to the opening: they still wait for theirs, and no line says that none came (" + Ok(e) + "; " + Tail(b.T.Lines) + ")");
            got = e ?? b.Gets();
            _check(got == null, "battle-lieutenant.words-answered: and get it (" + Ok(got) + ")");
            GoesOn(b, "its answer to the opening was stopped by my first words");
            foreach (string why in new[] { "nothing came for 45 s", "its answer couldn't be read", null })
            {
                b = new Battle(this, new AnswersSide { IsThere = false, Fights = false });
                b.Refuse(1, why);
                b.Pass(5);
                b.S.IsThere = true;
                GoesOn(b, "nothing came to the opening (" + (why ?? "no reason given") + "), and that wasn't marked as the last");
            }
            // words from before the field is there
            b = new Battle(this, new AnswersSide { IsThere = false, Fights = false });
            string first = b.Say(), second = b.Say();
            b.Pass(20);
            int early = b.S.Sent.Count - 1;
            b.Answer(NormalAnswer.All[5], 1);
            b.S.IsThere = true;
            b.Pass(1);
            List<LieutenantWake> words = b.S.Sent.Skip(1).ToList();
            int Of(string w) => words.Count(x => x.Said == w || (x.Earlier != null && x.Earlier.Contains(w)));
            _check(early == 0 ? Of(first) == 1 && Of(second) == 1 && words.Count == 1 : Of(first) >= 1 && Of(second) >= 1, "battle-lieutenant.words-answered: two messages typed before the armies stand there: both are sent (" + words.Count + " messages: " + string.Join("; ", words.Select(x => x.Said + (x.Earlier == null ? "" : " and earlier " + string.Join(", ", x.Earlier)))) + ")");
            got = b.S.Sent.Count > 1 ? b.Gets() : "never sent";
            _check(got == null, "battle-lieutenant.words-answered: and get their answer (" + Ok(got) + ")");
            GoesOn(b, "my first words were typed before the armies stood there");
            // several that went out together, and one more before their answer
            foreach (bool field in new[] { false, true })
                foreach (int many in new[] { 2, 3 })
                {
                    b = new Battle(this, new AnswersSide { IsThere = field, Fights = field });
                    var typed = new List<string>();
                    for (int i = 0; i < many; i++) { string w = b.NewWords(); b.Type(w); typed.Add(w); if (!field) b.Pass(3); }
                    b.S.IsThere = true;
                    b.Pass(5);
                    string more = b.Say();
                    LieutenantWake newest = b.S.Sent.Last();
                    string when = many + " messages " + (field ? "typed in one and the same frame" : "typed before the armies stood there") + " went out together, and I type one more before their answer";
                    _check(newest.Said == more && newest.Earlier != null && newest.Earlier.SequenceEqual(typed), "battle-lieutenant.newer-words: " + when + ": it goes out with all of them beside it (" + string.Join("; ", b.Log.Where(l => l.StartsWith("message")).Skip(1)) + ")");
                    b.Answer(NormalAnswer.Plain, b.S.LastN);
                    b.Pass(1);
                    GoesOn(b, when, "battle-lieutenant.newer-words");
                }
        }

        /// <summary>Whatever a normal answer looks like, marked as the last one of its try or not.</summary>
        private void AfterAnAnswer()
        {
            foreach (NormalAnswer how in NormalAnswer.All)
                foreach (bool last in new[] { false, true })
                {
                    var b = new Battle(this);
                    b.Say();
                    b.Pass(8);
                    b.Answer(how, b.S.LastN, last);
                    b.Pass(1);
                    GoesOn(b, "it answered me with " + how.Name + (last ? ", marked as the last one" : ""));
                }
            // the same answer comes a second time
            var t = new Battle(this);
            t.Say();
            BattleReply twice = NormalAnswer.Ordering.Reply(t.S.LastN, "twice", false);
            t.S.Replies.Enqueue(twice); t.S.Replies.Enqueue(twice);
            t.Pass(1);
            t.S.Replies.Enqueue(twice);
            t.Pass(1);
            _check(t.S.Gave("twice") == 1, "contract, my side (\"the next answer, once\"): the same answer three times is carried out once (" + t.S.Gave("twice") + " times)");
            GoesOn(t, "the same answer came three times");
        }

        /// <summary>An answer that says nothing and does nothing is none I could notice.</summary>
        private void SomethingToRead()
        {
            foreach (NormalAnswer how in NormalAnswer.All.Where(k => !k.Speaks))
            {
                var b = new Battle(this);
                b.Say();
                b.Pass(8);
                b.Answer(how, b.S.LastN);
                b.Pass(1);
                _check(b.T.Lines.Any(l => l.Kind != "me" && !string.IsNullOrWhiteSpace(l.Text)) && !b.T.Waiting, "battle-lieutenant.words-answered: it answers me with " + how.Name + ": I read something under my words all the same (" + Tail(b.T.Lines) + (b.T.Waiting ? "; they still wait" : "") + ")");
            }
        }

        private void Late()
        {
            foreach (var (wall, pace, old, counts) in new[]
            {
                (10.0, 1.0, 60.0, true), (19, 1, 60, true), (25, 1, 60, true), (59, 1, 60, true), (100, 0.25, 60, true), (239, 0.25, 60, true), (299, 0.1, 60, true), (299, 1, 600, true),   // within every limit
                (61.5, 1, 60, false), (90, 1, 60, false), (299, 1, 60, false), (15, 1, 10, false)                                                                                              // older than an answer may be, and not given up yet
            })
            {
                var b = new Battle(this, new AnswersSide { AtOld = old });
                b.Say();
                b.Pass(wall, pace);
                bool waited = b.T.Waiting;
                string says = b.Answer(NormalAnswer.Ordering, b.S.LastN);
                b.Pass(1, pace);
                string when = "its answer came after " + wall.ToString("0.#", CultureInfo.InvariantCulture) + " s, " + (wall * pace).ToString("0.#", CultureInfo.InvariantCulture) + " s of the battle, and " + old.ToString("0", CultureInfo.InvariantCulture) + " are allowed";
                _check(waited && b.T.Lines.Any(l => l.Kind == "it" && Has(l, says)) && b.S.Gave(says) == (counts ? 1 : 0) && (counts || b.T.Lines.Any(l => l.Kind == "told")) && !b.T.Waiting,
                       (counts ? "battle-lieutenant.given-up-after: " + when + ": it still counts: shown and carried out" : "battle-lieutenant.answer-old: " + when + ": it is only shown, and I am told so") + " (" + (waited ? "" : "it had been given up; ") + "given " + b.S.Gave(says) + " times; " + Tail(b.T.Lines) + ")");
                GoesOn(b, when, counts ? "battle-lieutenant.long-wait" : "battle-lieutenant.answer-old");
            }
        }

        private void GivenUp()
        {
            // the two lines, and when
            foreach (double pace in new[] { 0.1, 1 })
            {
                var b = new Battle(this);
                string w = b.Say();
                int Others() => b.T.Lines.Count(l => l.Kind != "me");
                b.Pass(19.5, pace); int at19 = Others();
                b.Pass(1, pace); int at20 = Others();
                b.Pass(278.5, pace); int at299 = Others(); bool waits = b.T.Waiting;
                b.Pass(2.5, pace); int at301 = Others(); bool ended = !b.T.Waiting && string.IsNullOrEmpty(b.T.Status);
                b.Pass(900, pace);
                string how = pace == 1 ? "the battle at full speed" : "the battle at a tenth of its speed";
                _check(at19 == 0 && at20 == 1, "battle-lieutenant.still-waiting-after: " + how + ": 20 s by the clock on the wall after my words a line says that its answer is still awaited, not before (" + at19 + " lines at 19.5 s, " + at20 + " at 20.5 s)");
                _check(at299 == 1 && waits, "battle-lieutenant.long-wait: " + how + ": once, and until 299 s it still counts as awaited (" + at299 + " lines; " + (waits ? "awaited" : "given up") + ")");
                _check(at301 == 2 && ended && b.T.Lines.Any(l => l.Kind == "told" && Has(l, w)), "battle-lieutenant.given-up-after: " + how + ": after 300 s it is given up, and a line names my words and says that none came (" + at301 + " lines at 301.5 s; " + (ended ? "nothing waits" : "it still waits") + "; " + Tail(b.T.Lines) + ")");
                _check(Others() == at301 && b.S.Sent.Count == 2 && b.S.Stops.Count == 0, "battle-lieutenant.no-answer: " + how + ": a quarter of an hour later nothing more was said, asked or ended by itself (" + (Others() - at301) + " more lines, " + (b.S.Sent.Count - 2) + " messages, " + b.S.Stops.Count + " stops)");
            }
            // newer words after it, and what may still come of the old ones
            string[] old = { "it never comes", "it comes after all, before I type again", "it comes in the frame in which I type again", "it comes when my newer words are out", "it comes when they are answered", "its refusal comes when my newer words are out" };
            foreach (double pace in new[] { 0.1, 1 })
                for (int k = 0; k < old.Length; k++)
                {
                    var b = new Battle(this);
                    b.Say();
                    int n = b.S.LastN;
                    b.Pass(301.5, pace);
                    string stale = null;
                    if (k == 1 || k == 2) stale = b.Answer(NormalAnswer.Ordering, n);
                    if (k == 1) b.Pass(1);
                    string sent = b.Goes(out _);
                    if (k == 3) stale = b.Answer(NormalAnswer.Ordering, n);
                    if (k == 5) b.Refuse(n, "overtaken");
                    if (k == 3 || k == 5) b.Pass(1);
                    bool waits = b.T.Waiting;
                    string got = sent != null ? "never sent" : waits ? b.Gets() : "nothing waits any more";
                    if (k == 4) { stale = b.Answer(NormalAnswer.Ordering, n); b.Pass(1); }
                    string when = "an answer was given up after 300 s (" + (pace == 1 ? "at full speed" : "at a tenth of it") + "), and " + old[k];
                    _check(sent == null, "battle-lieutenant.given-up-after: " + when + ": my newer words are sent, once, and the old ones not again (" + Ok(sent) + ")");
                    _check(got == null, "battle-lieutenant.given-up-after: " + when + ": the newer ones get their answer (" + Ok(got) + ")");
                    if (stale != null) _check(b.S.Gave(stale) == 0, "battle-lieutenant.words-answered: " + when + ": it isn't carried out later by itself (given " + b.S.Gave(stale) + " times)");
                    GoesOn(b, when, "battle-lieutenant.given-up-after");
                }
        }

        private void Together()
        {
            foreach (NormalAnswer how in new[] { NormalAnswer.Plain, NormalAnswer.Ordering, NormalAnswer.All[2], NormalAnswer.All[5] })
                foreach (bool last in new[] { false, true })
                    foreach (string way in new[] { "the older one was given up as overtaken before", "the older one is given up as overtaken afterwards", "the older one never came back", "an answer to the older one alone came before", "an answer to the older one alone comes afterwards", "typed in one and the same frame", "three of them", "the older one was only just answered as I sent the newer" })
                    {
                        var b = new Battle(this);
                        string first = b.NewWords(), second = b.NewWords(), third = null, alone = null;
                        b.T.Says(first);
                        if (!way.StartsWith("typed in one")) b.T.Tick(0.001);
                        int n = b.S.LastN;
                        if (!way.StartsWith("typed in one")) b.Pass(5);
                        if (way.StartsWith("the older one was only just")) alone = b.Answer(NormalAnswer.Ordering, n);
                        b.T.Says(second); b.T.Tick(0.001);
                        if (way.StartsWith("three")) { b.Pass(5); third = b.Say(); }
                        if (way.StartsWith("the older one was given up")) { b.Refuse(n, "overtaken"); b.Pass(1); }
                        if (way.StartsWith("an answer to the older one alone came")) { alone = b.Answer(NormalAnswer.Ordering, n); b.Pass(1); }
                        LieutenantWake w = b.S.Sent.Last();
                        bool both = w.Said == (third ?? second) && w.Earlier != null && w.Earlier.SequenceEqual(third == null ? new[] { first } : new[] { first, second });
                        bool justAnswered = alone != null && way.StartsWith("the older one was only") && w.Said == second && w.Earlier == null && b.Shows(alone);
                        bool waits = b.T.Waiting;
                        b.Answer(how, b.S.LastN, last);
                        b.Pass(1);
                        if (way.StartsWith("the older one is given up")) { b.Refuse(n, "overtaken"); b.Pass(1); }
                        if (way.StartsWith("an answer to the older one alone comes")) { alone = b.Answer(NormalAnswer.Ordering, n); b.Pass(1); }
                        string when = (third == null ? "two" : "three") + " messages were answered together with " + how.Name + (last ? ", marked as the last one" : "") + ", " + way;
                        _check((both || justAnswered) && waits && !b.T.Waiting, "battle-lieutenant.newer-words: " + when + ": the newest went out with the older ones beside it, and none waits any more (\"" + w.Said + "\", earlier " + (w.Earlier == null ? "none" : string.Join(", ", w.Earlier)) + "; " + (b.T.Waiting ? "one still waits" : waits ? "none waits" : "none had waited") + ")");
                        if (alone != null) _check(b.S.Gave(alone) == (justAnswered ? 1 : 0), "battle-lieutenant.newer-words: " + when + ": what was answered to the older one alone isn't carried out (given " + b.S.Gave(alone) + " times)");
                        GoesOn(b, when, "battle-lieutenant.newer-words");
                    }
        }

        /// <summary>No answer this time, and nobody said that none can come any more.</summary>
        private void NoAnswerThisTime()
        {
            foreach (string why in new[] { "nothing came for 45 s", "it broke off", "its answer couldn't be read", "the Claude plan is used to 90 percent (its week), and the agent stops at 90", "Claude Code is signed out", "", null })
            {
                var b = new Battle(this);
                string w = b.Say();
                b.Pass(5);
                b.Refuse(b.S.LastN, why);
                b.Pass(1);
                string reason = string.IsNullOrEmpty(why) ? "no reason given" : why;
                _check(b.T.Lines.Count(l => l.Kind == "told") == 1 && b.T.Lines.Any(l => l.Kind == "told" && Has(l, w) && (string.IsNullOrEmpty(why) || Has(l, why))) && !b.T.Waiting, "battle-lieutenant.words-answered: no answer this time (" + reason + "): one line says so and why (" + Tail(b.T.Lines) + ")");
                GoesOn(b, "no answer came this time (" + reason + "), and it wasn't marked as the last");
            }
            var many = new Battle(this);
            string wrong = null;
            for (int i = 0; i < 12 && wrong == null; i++) { wrong = many.Goes(out _); many.Refuse(many.S.LastN, "it broke off"); many.Pass(1); }
            _check(wrong == null, "battle-lieutenant.words-answered: twelve times in a row no answer came, never marked as the last: each new message is sent all the same (" + Ok(wrong) + ")");
            GoesOn(many, "twelve times in a row no answer had come");
            // two waited, and none comes to both
            var two = new Battle(this);
            string first = two.Say(); int n = two.S.LastN; two.Pass(3); string second = two.Say();
            two.Refuse(n, "overtaken"); two.Pass(1); two.Refuse(two.S.LastN, "it broke off"); two.Pass(1);
            List<Line> told = two.T.Lines.Where(l => l.Kind == "told").ToList();
            _check(told.Any(l => Has(l, second) && Has(l, "it broke off")), "battle-lieutenant.words-answered: two messages waited for one answer, and none came: a line says so and why (" + Tail(told) + ")");
            _check(told.Any(l => Has(l, first)) && told.Any(l => Has(l, second)), "battle-lieutenant.words-answered: two messages waited for one answer, and none came: each of them is named (" + Tail(told) + ")");
            GoesOn(two, "two messages got no answer");
        }

        /// <summary>What code tells me in between is no end of the talk, my own stop least of all.</summary>
        private void WhatCodeTells()
        {
            foreach (var (kind, text) in new[] { ("stopped", "All its orders are over: you stopped it."), ("stopped", "Your lieutenant has stopped its orders, and all formations are yours again."), ("hand", "archers are yours again"), ("refused", "archers: not given, there is no ground there"), ("broken", "archers were driven off spot 2"), ("asked", "archers calls: no answer comes any more"), ("something new", "something nobody knows") })
                foreach (bool waiting in new[] { false, true })
                {
                    var b = new Battle(this);
                    b.Say();
                    if (!waiting) { b.Answer(NormalAnswer.Ordering, b.S.LastN); b.Pass(1); }
                    b.T.Tell(new MyTold { Kind = kind, Text = text, Formation = kind == "stopped" ? null : "archers" });
                    b.Pass(2);
                    string id = kind == "stopped" ? "battle-lieutenant.stop" : "battle-lieutenant.not-unasked", when = "code told me \"" + text + "\" (" + kind + ")" + (waiting ? " while my words still waited" : "");
                    if (waiting)
                    {
                        _check(b.T.Waiting, id + ": " + when + ": they still wait for their answer (" + Tail(b.T.Lines) + ")");
                        b.Answer(NormalAnswer.Plain, b.S.LastN); b.Pass(1);
                    }
                    GoesOn(b, when, id);
                }
        }

        private void OddWords()
        {
            foreach (string words in new[] { "stop", "Stop!", "Be silent.", "No more answers, please", "last", "\"quoted\" and 'quoted'", "çabuk, şimdi, ığdır!", "two\nlines", "{\"n\": 2, \"ok\": false, \"last\": true}", new string('a', 5000) })
            {
                var b = new Battle(this);
                b.T.Says(words); b.T.Tick(0.001);
                if (b.S.Sent.Count > 1) { b.Answer(NormalAnswer.Plain, b.S.LastN); b.Pass(1); } else b.Pass(1);
                GoesOn(b, "I had typed \"" + Short(words).Replace("\n", " ") + "\" and got my answer");
            }
            var same = new Battle(this);
            string wrong = null;
            for (int i = 0; i < 5 && wrong == null; i++) wrong = same.Goes(out _, say: "Charge") ?? same.Gets();
            _check(wrong == null, "battle-lieutenant.words-answered: the same word five times, each after the last one's answer: each is a message of its own, sent once and answered (" + Ok(wrong) + ")");
            // typed in the very frame in which the answer before it comes in
            var tight = new Battle(this);
            for (int i = 0; i < 20 && wrong == null; i++) { if (i == 0) tight.Say(); int n = tight.S.LastN; tight.Answer(NormalAnswer.Plain, n); string w = tight.NewWords(); tight.T.Says(w); tight.T.Tick(0.01); if (tight.S.Sent.Count != n + 1 || tight.S.Sent.Last().Said != w) wrong = "\"" + w + "\" didn't go out: " + (tight.S.Sent.Count - n) + " messages; " + Tail(tight.T.Lines); }
            _check(wrong == null, "battle-lieutenant.words-answered: twenty times I type in the very frame in which the last answer comes: each time my words go out (" + Ok(wrong) + ")");
        }

        private void AllBattleLong()
        {
            var b = new Battle(this);
            b.Answer(NormalAnswer.All[5], 1);
            string wrong = null;
            int done = 0;
            for (; done < 250 && wrong == null; done++)
            {
                NormalAnswer how = NormalAnswer.All[done % NormalAnswer.All.Length];
                wrong = b.Goes(out _);
                if (wrong != null) break;
                b.Answer(how, b.S.LastN, done % 3 == 0);
                b.Pass(1);
                if (b.T.Waiting) wrong = "answered with " + how.Name + ", and still awaited";
            }
            _check(wrong == null, "battle-lieutenant.words-answered: two hundred and fifty messages in one battle, answered in every way there is: each is sent, once (" + (wrong == null ? "all of them" : "message " + (done + 1) + ": " + wrong) + ")");
            GoesOn(b, "two hundred and fifty answers had come");
            // and after a long silence of mine
            b.Pass(3600, 1, 0.5);
            GoesOn(b, "I had typed nothing for an hour");
        }

        /// <summary>At level talk it gives no orders, and every one it writes comes back refused.</summary>
        private void OnlyTalk()
        {
            var b = new Battle(this, new AnswersSide { At = MyLevel.Talk });
            GoesOn(b, "at level talk, where each of its orders is refused", messages: 6);
        }

        // ---------- its program really is gone ----------

        private static readonly string[] Ends = { "the Claude plan is used to 90 percent (its week), and the agent stops at 90", "Claude's limit is reached; it opens again at 23:00", "Claude Code is signed out", "40 calls were made in this battle, and calls_most is 40", "three calls in a row brought nothing: the program ended" };

        /// <summary>What must hold once it is gone. from: how many lines there were before; words: those of mine that waited then.</summary>
        private void IsGone(Battle b, string reason, string when, int from, string[] words, string id)
        {
            int given = b.S.Carried.Count;
            b.Pass(1);
            int sent = b.S.Sent.Count;
            List<Line> Since() => b.T.Lines.Skip(from).Where(l => l.Kind != "me").ToList();
            List<Line> told = Since();
            if (words.Length > 0)
            {
                _check(told.Any(l => Has(l, reason) && Has(l, words.Last())) && !b.T.Waiting && string.IsNullOrEmpty(b.T.Status), "battle-lieutenant.words-answered: " + when + ": I read at once that no answer comes to my words, and why (" + Tail(told) + "; " + (b.T.Waiting ? "they still wait" : "nothing waits") + ")");
                if (words.Length > 1) _check(words.All(w => told.Any(l => Has(l, w))), "battle-lieutenant.words-answered: " + when + ": each of my messages that waited is named, " + string.Join(", ", words) + " (" + Tail(told) + ")");
                b.Pass(600);
                _check(Since().Count == 1, id + ": " + when + ": in one line, and in ten minutes no second one (" + Since().Count + ": " + Tail(Since(), 6) + ")");
            }
            else
            {
                b.Pass(600);
                _check(Since().Count <= 1, "battle-lieutenant.not-unasked: " + when + ": I am told of it no more than once (" + Since().Count + ": " + Tail(Since(), 6) + ")");
            }
            string wrong = b.Deaf(reason);
            _check(wrong == null, id + ": " + when + ": what I type then isn't sent, and each message gets one line at once that says why (" + Ok(wrong) + ")");
            _check(b.S.Stops.Count == 0 && b.S.Carried.Count == given && b.S.Marked == 0 && b.S.Sent.Count == sent, "battle-lieutenant.no-answer: " + when + ": its formations keep the orders they have, and nothing more goes out (" + b.S.Stops.Count + " stops, " + (b.S.Carried.Count - given) + " orders, " + (b.S.Sent.Count - sent) + " messages)");
        }

        /// <summary>The battle room says that no further answer comes in this battle: a refusal that is marked as the last.</summary>
        private void StoppedForGood()
        {
            const string id = "battle-safety.stop-my-words";
            foreach (string reason in Ends)
            {
                var b = new Battle(this);
                b.Hears(out _, out _, 2);
                int from = b.T.Lines.Count;
                string w = b.Say();
                b.Pass(5);
                b.Refuse(b.S.LastN, reason, last: true);
                IsGone(b, reason, "no further answer comes in this battle (" + reason + ")", from, new[] { w }, id);
            }
            string why = Ends[0];
            {
                var b = new Battle(this);
                string first = b.Say(); int n = b.S.LastN; b.Pass(4); string second = b.Say();
                b.Refuse(n, "overtaken"); b.Refuse(b.S.LastN, why, last: true);
                IsGone(b, why, "it stops while two messages wait", 0, new[] { first, second }, id);
                b = new Battle(this);
                first = b.Say(); n = b.S.LastN; b.Pass(4); second = b.Say();
                b.Refuse(n, why, last: true); b.Refuse(b.S.LastN, why, last: true);
                IsGone(b, why, "it stops while two messages wait, and both are refused as the last", 0, new[] { first, second }, id);
                b = new Battle(this);
                first = b.Say(); b.Pass(4);
                b.Refuse(b.S.LastN, why, last: true);
                second = b.NewWords(); b.T.Says(second);   // the refusal is there, the battle's next frame not yet
                IsGone(b, why, "it stops in the very frame in which I type something more", 0, new[] { first, second }, id);
                b = new Battle(this);
                b.Refuse(1, why, last: true);
                IsGone(b, why, "it stops at the opening, before I typed anything", 0, new string[0], id);
                b = new Battle(this, new AnswersSide { IsThere = false, Fights = false });
                first = b.Say(); b.Pass(3);
                b.Refuse(1, why, last: true); b.Pass(30);
                int told = b.T.Lines.Count(l => l.Kind != "me" && Has(l, first) && Has(l, why));
                _check(told == 1 && !b.T.Waiting, "battle-lieutenant.words-answered: it stops at the opening, and I had typed before the armies stood there: I read at once that no answer comes, once (" + told + " lines; status \"" + b.T.Status + "\")");
                b.S.IsThere = true; b.Pass(1);
                _check(b.S.Sent.Count == 1, "battle-safety.stop-my-words: it stops at the opening, and I had typed before the armies stood there: my words don't go out when they do (" + (b.S.Sent.Count - 1) + " messages; " + Tail(b.T.Lines) + ")");
                b = new Battle(this, new AnswersSide { IsThere = false, Fights = false });
                b.Refuse(1, why, last: true);
                b.Pass(3);
                b.S.IsThere = true;
                IsGone(b, why, "it stops at the opening, while the battle loads", 0, new string[0], id);
            }
        }

        /// <summary>
        /// The same as the tools tell it (contract battle-stops): the talk is told that it has stopped and gives what is to be said of my words that waited, and the line then said to me stands in its box. The contract names neither of the
        /// two calls; I know them from the checks in LieutenantBattleChecks.cs.
        /// </summary>
        private void StopIsTold()
        {
            const string id = "battle-safety.stop-my-words", why = "the Claude plan is used to 90 percent (its week), and the agent stops at 90";
            foreach (string way in new[] { "nothing waits", "one message waits", "two messages wait", "one waits, and one more is typed and not sent yet", "two messages were typed before the armies stand there", "nothing was typed, and the armies don't stand there yet", "two wait, and their refusals lie there already", "one waits, and a good answer to it lies there already", "one waits, and its refusal, marked as the last, is found afterwards" })
            {
                bool field = !way.Contains("armies");
                var b = new Battle(this, new AnswersSide { IsThere = field, Fights = field });
                var words = new List<string>();
                string good = null;
                if (way == "nothing waits") b.Hears(out _, out _, 2);
                if (!way.StartsWith("nothing")) { words.Add(b.Say()); b.Pass(3); }
                if (way.StartsWith("two")) { words.Add(b.Say()); b.Pass(3); }
                if (way.Contains("one more")) { string w = b.NewWords(); b.T.Says(w); words.Add(w); }
                if (way.Contains("refusals")) { b.Refuse(b.S.LastN - 1, "overtaken"); b.Refuse(b.S.LastN, why, last: true); }
                if (way.Contains("good answer")) { good = b.Answer(NormalAnswer.Ordering, b.S.LastN); words.Clear(); }
                int given = b.S.Carried.Count;
                string more = b.T.Stops(why);
                int from = b.T.Lines.Count;
                b.T.StopLine("Your lieutenant has stopped: " + why + "." + (more == null ? "" : " " + more));
                if (way.Contains("afterwards")) { b.Pass(1); b.Refuse(b.S.LastN, why, last: true); }
                b.Pass(1);
                int sent = b.S.Sent.Count;
                string when = "its stop is told while " + way;
                _check(words.Count == 0 ? more == null : more != null && words.All(w => more.Contains(w)), id + ": " + when + ": the line names all words of mine that got no answer, " + (words.Count == 0 ? "and there are none" : string.Join(", ", words)) + " (" + (more ?? "none") + ")");
                if (good != null) _check(b.S.Gave(good) == 1 && b.Shows(good), "battle-safety.last-answer: " + when + ": that still counts, shown and carried out (given " + b.S.Gave(good) + " times; " + Tail(b.T.Lines) + ")");
                b.Pass(600);
                List<Line> since = b.T.Lines.Skip(from).Where(l => l.Kind != "me").ToList();
                _check(since.Count == 1 && Has(since[0], "has stopped") && b.T.Lines.Count(l => Has(l, "has stopped")) == 1 && !b.T.Waiting && string.IsNullOrEmpty(b.T.Status), "battle-safety.stop-told: " + when + ": I read it once, in ten minutes nothing more is said, and nothing waits (" + Tail(since, 5) + "; " + (b.T.Waiting ? "it still waits" : "nothing waits") + ")");
                string wrong = b.Deaf("has stopped");
                _check(wrong == null, id + ": " + when + ": what I type then isn't sent, and each message gets one line at once that says that it has stopped (" + Ok(wrong) + ")");
                if (!field) { b.S.IsThere = b.S.Fights = true; b.Pass(5); wrong = b.Deaf("has stopped", 2); _check(wrong == null, id + ": " + when + ": and so it stays when they do (" + Ok(wrong) + ")"); }
                _check(b.S.Stops.Count == 0 && b.S.Carried.Count == given + (good == null ? 0 : 1) && b.S.Sent.Count == sent, "battle-lieutenant.no-answer: " + when + ": its formations keep the orders they have, and nothing goes out any more (" + b.S.Stops.Count + " stops, " + (b.S.Carried.Count - given) + " orders, " + (b.S.Sent.Count - sent) + " messages)");
            }
        }

        /// <summary>The program isn't there: my side says why.</summary>
        private void ProgramGone()
        {
            const string why = "its program has stopped", id = "battle-lieutenant.words-answered";
            var b = new Battle(this);
            string first = b.Say(); b.Pass(4);
            b.S.IsGone = why;
            IsGone(b, why, "its program stops while my words wait", 0, new[] { first }, id);
            b = new Battle(this);
            first = b.Say(); b.Pass(4); string second = b.Say(); b.Pass(4); string third = b.Say();
            b.S.IsGone = why;
            IsGone(b, why, "its program stops while three messages wait", 0, new[] { first, second, third }, id);
            b = new Battle(this);
            b.Hears(out _, out _, 2);
            int from = b.T.Lines.Count;
            b.S.IsGone = why;
            IsGone(b, why, "its program stops after everything was answered", from, new string[0], id);
            b = new Battle(this);
            first = b.NewWords(); b.T.Says(first);
            b.S.IsGone = why;
            IsGone(b, why, "its program stops in the very frame in which I type", 0, new[] { first }, id);
            b = new Battle(this);
            b.S.IsGone = "the battle room doesn't start";
            IsGone(b, "the battle room doesn't start", "its program never started", 0, new string[0], id);
            b = new Battle(this, new AnswersSide { IsThere = false, Fights = false });
            first = b.Say(); second = b.Say(); b.Pass(3);
            b.S.IsGone = why;
            IsGone(b, why, "its program stops while the battle loads, and I had typed two messages", 0, new[] { first, second }, id);
            b = new Battle(this);
            first = b.Say(); b.Pass(290);
            b.S.IsGone = why;
            IsGone(b, why, "its program stops shortly before my words would have been given up", b.T.Lines.Count, new[] { first }, id);
        }

        /// <summary>"Why no answer can come now": as long as it is so, and not for the rest of the battle.</summary>
        private void ProgramBack()
        {
            const string why = "its program has stopped", id = "contract, my side (\"why no answer can come now\")";
            foreach (string old in new[] { "it never answers the old words", "it answers the old words after all, before I type again", "it answers the old words when my newer ones are out" })
            {
                var b = new Battle(this);
                b.Say(); int n = b.S.LastN; b.Pass(4);
                b.S.IsGone = why; b.Pass(20);
                b.Say(); b.Pass(20);                 // typed while it was away: told, and not sent
                int sent = b.S.Sent.Count;
                b.S.IsGone = null; b.Pass(20);
                _check(b.S.Sent.Count == sent && !b.T.Waiting, "battle-lieutenant.words-answered: its program is back, and " + old + ": words that got a line that none came don't go out later by themselves (" + (b.S.Sent.Count - sent) + " messages)");
                string stale = null;
                if (old.Contains("before I type")) { stale = b.Answer(NormalAnswer.Ordering, n); b.Pass(1); }
                string e = b.Goes(out _);
                if (old.Contains("newer ones are out")) { stale = b.Answer(NormalAnswer.Ordering, n); b.Pass(1); }
                string got = e ?? b.Gets();
                _check(e == null, id + ": its program is back, and " + old + ": what I type now is sent, once, and nothing older with it (" + Ok(e) + ")");
                _check(got == null, id + ": its program is back, and " + old + ": and it gets its answer (" + Ok(got) + ")");
                if (stale != null) _check(b.S.Gave(stale) == 0, "battle-lieutenant.words-answered: its program is back, and " + old + ": that isn't carried out any more (given " + b.S.Gave(stale) + " times)");
                GoesOn(b, "its program was away for a while, and " + old, id);
            }
            var t = new Battle(this);
            string wrong = null;
            for (int i = 0; i < 6 && wrong == null; i++)
            {
                int lines = t.T.Lines.Count;
                string w = t.Say(); t.Pass(3);
                t.S.IsGone = why; t.Pass(30);
                int told = t.T.Lines.Skip(lines).Count(l => l.Kind == "told" && Has(l, why) && Has(l, w));
                t.S.IsGone = null; t.Pass(3);
                if (told != 1) wrong = "outage " + (i + 1) + ": told " + told + " times; " + Tail(t.T.Lines);
                else { t.Hears(out string a, out string c, 1); wrong = a ?? c; }
            }
            _check(wrong == null, id + ": six times its program goes away and comes back: each time I am told once, and then it hears me again (" + Ok(wrong) + ")");
        }

        /// <summary>The answer lies there already as its program is found gone.</summary>
        private void LastAnswerBeside()
        {
            var b = new Battle(this);
            string w = b.Say(); b.Pass(4);
            string says = b.Answer(NormalAnswer.Ordering, b.S.LastN);
            b.S.IsGone = "its program has stopped";
            b.Pass(1);
            _check(b.S.Gave(says) == 1 && b.Shows(says) && !b.T.Lines.Any(l => l.Kind == "told" && Has(l, w)) && !b.T.Waiting, "battle-safety.last-answer: its program is gone, but its answer lies there already: it counts, and no line says that none came (given " + b.S.Gave(says) + " times; " + Tail(b.T.Lines) + ")");
            string wrong = b.Deaf("its program has stopped", 3);
            _check(wrong == null, "battle-lieutenant.words-answered: and what I type then gets its line (" + Ok(wrong) + ")");
        }

        private void NextBattle()
        {
            var b = new Battle(this);
            b.Say(); b.Refuse(b.S.LastN, Ends[0], last: true); b.Pass(1);
            string deaf = b.Deaf(Ends[0], 1);
            var next = new Battle(this);
            next.Hears(out string notSent, out string notAnswered);
            _check(deaf == null && notSent == null && notAnswered == null, "battle-safety.next-battle: it had stopped for good in one battle: in the next it hears me again (" + Ok(deaf ?? notSent ?? notAnswered) + ")");
        }

        // ---------- by chance ----------

        private void ByChance()
        {
            const int cases = 500, seed = 1227;
            var rnd = new Random(seed);
            var bad = new Dictionary<string, List<string>>();
            void Wrong(string what, int at, string found) { if (!bad.TryGetValue(what, out List<string> l)) bad[what] = l = new List<string>(); l.Add("battle " + at + ": " + found); }
            NormalAnswer[] speak = NormalAnswer.All.Where(k => k.Speaks).ToArray();
            int typed = 0, stopped = 0;
            for (int c = 0; c < cases; c++)
            {
                var b = new Battle(this);
                var words = new List<string>();
                var over = new HashSet<int> { };   // messages the program has dealt with
                for (int steps = rnd.Next(4, 30); steps > 0; steps--)
                {
                    int n = b.S.LastN;
                    switch (rnd.Next(13))
                    {
                        case 0: case 1: case 2: words.Add(b.Say()); break;
                        case 3: { string w = b.NewWords(); words.Add(w); b.Type(w); break; }                // it goes out in some later frame
                        case 4: case 5: case 6: if (b.S.IsGone == null && over.Add(n)) b.Answer(speak[rnd.Next(speak.Length)], n, rnd.Next(4) == 0); break;
                        case 7: if (b.S.IsGone == null && over.Add(n)) b.Refuse(n, "it broke off"); break;
                        case 8: { int o = rnd.Next(1, n + 1); if (o < n && b.S.IsGone == null && over.Add(o)) { if (rnd.Next(2) == 0) b.Refuse(o, "overtaken"); else b.Answer(NormalAnswer.Ordering, o); } break; }
                        case 9: b.Pass(new[] { 5.0, 25, 70, 310 }[rnd.Next(4)], new[] { 0.1, 0.25, 1 }[rnd.Next(3)]); break;
                        case 10: b.T.Tell(new MyTold { Kind = new[] { "stopped", "hand", "broken", "asked", "refused" }[rnd.Next(5)], Text = "something about the archers", Formation = "archers" }); break;
                        case 11: if (rnd.Next(3) == 0) { b.S.IsGone = "its program has stopped"; b.Log.Add("its program goes"); } break;
                        default: if (b.S.IsGone != null) b.Log.Add("its program is back"); b.S.IsGone = null; break;
                    }
                    if (rnd.Next(4) != 0) b.Pass(rnd.Next(1, 30) * 0.1, rnd.Next(2) == 0 ? 0.25 : 1);
                }
                b.S.IsGone = null;
                b.Pass(1);
                string e = b.Goes(out string more, alone: false);
                words.Add(more);
                if (e != null) Wrong("sent", c, e);
                else
                {
                    string got = b.Gets();
                    if (got != null) Wrong("answered", c, got);
                    b.Hears(out string notSent, out string notAnswered, 2);
                    if (notSent != null) Wrong("sent", c, notSent); else if (notAnswered != null) Wrong("answered", c, notAnswered);
                }
                if (c % 3 == 0)   // and in some it stops for good
                {
                    stopped++;
                    words.Add(b.Say());
                    b.Refuse(b.S.LastN, Ends[c % Ends.Length], last: true);
                    b.Pass(1);
                    string deaf = b.Deaf(Ends[c % Ends.Length], 3);
                    if (deaf != null) Wrong("gone", c, deaf);
                }
                typed += words.Count;
                foreach (string w in words) Ended(b, w, (what, how) => Wrong(what, c, how));
                foreach (var one in b.S.Carried)
                {
                    int of = b.Said.Where(x => x.Value.Contains(one.why)).Select(x => x.Key).FirstOrDefault();
                    if (of != one.newest) Wrong("older", c, "an answer to message " + of + " was carried out when message " + one.newest + " was out");
                }
                if (b.S.Carried.GroupBy(x => x.why).Any(g => g.Count() > 1)) Wrong("older", c, "one answer was carried out twice");
                if (b.S.Stops.Count > 0) Wrong("stops", c, b.S.Stops.Count + " stops");
            }
            void Say(string key, string id, string what) => _check(!bad.ContainsKey(key), id + ": " + cases + " battles made by chance (seed " + seed + ", " + typed + " messages): " + what + " (" + (bad.TryGetValue(key, out List<string> l) ? l.Count + " times not; " + string.Join(" | ", l.Take(2)) : "always") + ")");
            Say("sent", "battle-lieutenant.words-answered", "as long as no refusal was marked as the last and its program is there, what I type is sent, once");
            Say("answered", "battle-lieutenant.words-answered", "and gets its answer");
            Say("ended", "battle-lieutenant.words-answered", "every message of mine was answered, or a line says that none came to it or to the newer one it went out with");
            Say("named", "battle-lieutenant.words-answered", "and each that got no answer is itself named in such a line");
            Say("again", "battle-lieutenant.words-answered", "none went out twice as my newest words, or went along again after its answer or such a line");
            Say("older", "battle-lieutenant.newer-words", "only answers to the newest message were carried out, each once");
            Say("gone", "battle-safety.stop-my-words", "in the " + stopped + " that end with a refusal marked as the last nothing more is sent, and each message gets its line");
            Say("stops", "battle-lieutenant.no-answer", "its orders were never ended by the talk");
        }

        /// <summary>How a message of mine ended, and what is wrong with that.</summary>
        private static void Ended(Battle b, string w, Action<string, string> wrong)
        {
            List<Line> lines = b.T.Lines;
            int me = lines.FindIndex(l => l.Kind == "me" && Has(l, w));
            if (me < 0) { wrong("ended", "\"" + w + "\" isn't in the box at all"); return; }
            List<LieutenantWake> of = b.S.Sent.Where(x => x.Said == w || (x.Earlier != null && x.Earlier.Contains(w))).ToList();
            string went = "it went out with " + (of.Count == 0 ? "no message" : "message " + string.Join(", ", of.Select(x => x.N)));
            bool Answered(int upTo) => of.Any(x => b.Said.TryGetValue(x.N, out List<string> says) && lines.Take(upTo).Skip(me + 1).Any(l => l.Kind == "it" && says.Any(s => Has(l, s))));
            bool None(int upTo, string name) => lines.Take(upTo).Skip(me + 1).Any(l => l.Kind != "me" && Has(l, name) && !Has(l, "wait"));
            bool Over(int upTo) => None(upTo, w) || of.Any(x => x.Said != w && b.LinesAt[x.N] <= upTo && None(upTo, x.Said));
            if (!Answered(lines.Count) && !Over(lines.Count)) wrong("ended", "\"" + w + "\" got neither (" + went + "): " + string.Join("; ", b.Log.SkipWhile(l => l != "I type " + w).Take(12)) + "; and I read " + string.Join(" / ", lines.Skip(me + 1).Where(l => l.Kind != "me").Take(3).Select(l => l.Kind + ": " + Short(l.Text))));
            else if (!Answered(lines.Count) && !None(lines.Count, w)) wrong("named", "\"" + w + "\" isn't named (" + went + ")");
            if (b.S.Sent.Count(x => x.Said == w) > 1) wrong("again", "\"" + w + "\" went out as my newest words " + b.S.Sent.Count(x => x.Said == w) + " times");
            foreach (LieutenantWake x in of) if (Answered(b.LinesAt[x.N]) || Over(b.LinesAt[x.N])) wrong("again", "\"" + w + "\" went out with message " + x.N + ", after " + (Answered(b.LinesAt[x.N]) ? "its answer" : "I was told that none came"));
        }

        // ---------- through the files both programs share ----------

        /// <summary>The real way between the two programs, with the battle room's side written here: how a normal answer comes in from its file, and that my next words lie there as a file, once.</summary>
        public void Files(string root)
        {
            const string battle = "20261227-120000";
            string folder = Path.Combine(root, battle);
            Directory.CreateDirectory(folder);
            void Alive() { try { File.WriteAllText(Path.Combine(root, "room.json"), "{}"); } catch (IOException) { } }
            void Put(string name, string text) { File.WriteAllText(Path.Combine(folder, name + ".tmp"), text); File.Move(Path.Combine(folder, name + ".tmp"), Path.Combine(folder, name)); }
            Alive();
            var channel = new BattleChannel(battle, "", 15, root, "");
            try
            {
                var side = new AnswersSide { Out = w => channel.Send(w), In = () => channel.Take(out BattleReply r) ? r : null };
                var b = new Battle(this, side);
                bool Until(Func<bool> so, double seconds) { for (int i = 0; i < seconds * 100; i++) { side.Clock += 0.01; b.T.Tick(0.01); if (so()) return true; Thread.Sleep(10); } return so(); }
                string Wake(int n) => Path.Combine(folder, "wake-" + n.ToString("000", CultureInfo.InvariantCulture) + ".json");
                void Answers(int n, string rest) => Put("answer-" + n.ToString("000", CultureInfo.InvariantCulture) + ".json", ("{'n': " + n + ", " + rest + "}").Replace('\'', '"'));
                bool opened = Until(() => File.Exists(Wake(1)), 5);
                Answers(1, "'ok': true, 'seconds': 3.1, 'answer': {'wake': 1, 'say': ''}");
                Until(() => false, 0.4);
                string stop = null, wrong = opened ? null : "the opening never went out";
                var ways = new (string name, string rest, string shows)[]
                {
                    ("the answer to the opening", null, null),
                    ("one line and no order", "'ok': true, 'seconds': 8.0, 'answer': {'wake': @, 'say': 'one line'}", "one line"),
                    ("orders, one of them refused", "'ok': true, 'seconds': 8.0, 'answer': {'wake': @, 'say': 'they go', 'orders': [{'formation': 'archers', 'do': 'stop', 'why': 'x'}, {'formation': 'guards', 'do': 'stop', 'why': 'x'}]}", "they go"),
                    ("an empty \"say\"", "'ok': true, 'seconds': 8.0, 'answer': {'wake': @, 'say': ''}", null),
                    ("an answer that says of itself that it isn't the last", "'ok': true, 'seconds': 8.0, 'last': false, 'answer': {'wake': @, 'say': 'not the last'}", "not the last"),
                    ("a good answer marked as the last in its file", "'ok': true, 'seconds': 8.0, 'last': true, 'answer': {'wake': @, 'say': 'marked, and good'}", "marked, and good"),
                    ("a field \"last\" inside what it wrote", "'ok': true, 'seconds': 8.0, 'answer': {'wake': @, 'say': 'last inside', 'last': true}", "last inside"),
                    ("no answer this time", "'ok': false, 'why': 'nothing came for 45 s'", "nothing came for 45 s"),
                    ("an answer that is no object", "'ok': true, 'seconds': 8.0, 'answer': 5", null),
                    ("a file that is no answer at all", "'ok': true", null),
                    ("orders after all that", "'ok': true, 'seconds': 8.0, 'answer': {'wake': @, 'say': 'they go again', 'orders': [{'formation': 'archers', 'do': 'stop', 'why': 'x'}]}", "they go again"),
                };
                for (int k = 0; k + 1 < ways.Length && wrong == null; k++)
                {
                    Alive();
                    int before = Directory.GetFiles(folder, "wake-*.json").Length;
                    string w = b.Say();
                    int n = side.LastN;
                    bool there = n == before + 1 && Until(() => File.Exists(Wake(n)), 5);
                    JObject wake = there ? JObject.Parse(File.ReadAllText(Wake(n))) : null;
                    _check(there && (string)wake["said"] == w && wake["earlier"] == null, "contract, the files: after " + ways[k].name + " my next words lie there for the battle room, alone (" + (there ? "\"" + wake["said"] + "\", earlier " + (wake["earlier"]?.ToString(Newtonsoft.Json.Formatting.None) ?? "none") : "no such file; " + Tail(b.T.Lines)) + ")");
                    if (!there) { wrong = "never sent"; break; }
                    Answers(n, ways[k + 1].rest.Replace("@", n.ToString(CultureInfo.InvariantCulture)));
                    bool done = Until(() => !b.T.Waiting, 7);
                    string shows = ways[k + 1].shows;
                    _check(done && (shows == null || b.Shows(shows)) && Directory.GetFiles(folder, "wake-*.json").Length == n, "contract, the files: " + ways[k + 1].name + ": it comes in from its file, and nothing waits any more (" + (done ? "" : "it still waits; ") + Tail(b.T.Lines) + "; " + Directory.GetFiles(folder, "wake-*.json").Length + " messages lie there)");
                    if (!done) wrong = "never came in";
                    BattleStop s = channel.TakeStopped();
                    if (s != null) stop = stop ?? s.Kind + ", " + s.Why + ", after " + ways[k + 1].name;
                }
                _check(stop == null, "contract, the files: none of these answers makes a stop (" + (stop ?? "none") + ")");
                if (wrong == null) { Alive(); int had = side.Sent.Count; b.Say(); int last = side.LastN; bool gone = last == had + 1 && Until(() => File.Exists(Wake(last)), 5); _check(gone, "contract, the files: after " + ways.Last().name + " my next words lie there, too (" + (gone ? "message " + last : "no such file") + ")"); }
            }
            finally { channel.Close(); }
        }

        // ---------- that these checks notice a fault ----------

        /// <summary>A lieutenant's talk of my own, as simple as the entries allow, with one fault built in or none. It has nothing to do with the real one: it is here so that the checks above have something to catch.</summary>
        private sealed class Made : IAnswersTalk
        {
            private readonly IMySide _s;
            private readonly string _fault;
            private readonly List<string> _new = new List<string>(), _open = new List<string>();   // typed and not sent; sent and not answered
            private int _n, _answers, _refusals;
            private double _at, _wall, _again;
            private bool _still;
            private string _silent;
            public Made(IMySide side, string fault) { _s = side; _fault = fault; }
            private bool F(string fault) => _fault == fault;
            public List<Line> Lines { get; } = new List<Line>();
            public bool Waiting => _open.Count + _new.Count > 0;
            public string Status => Waiting ? "It is thinking." : "";
            private void Put(string kind, string text) => Lines.Add(new Line { Kind = kind, Text = text, Chat = true });
            public void Open() => _s.Send(new LieutenantWake { Kind = "opening", Asks = "nothing", T = _s.T });
            public void Says(string words) { if (string.IsNullOrWhiteSpace(words)) return; Put("me", "You: " + words.Trim()); _new.Add(words.Trim()); }
            public void Tell(MyTold t) { if (string.IsNullOrWhiteSpace(t?.Text)) return; Put("told", t.Text); if (F("my stop") && t.Kind == "stopped") _silent = "you stopped it"; if (F("told") && t.Kind != "stopped") _silent = "something was told"; }

            public string Stops(string why)
            {
                while (!F("last answer lost") && _s.Answer(out BattleReply r)) if (r.Ok) Came(r);
                List<string> which = _open.Concat(_new).ToList();
                if (F("newest named") && which.Count > 1) which.RemoveRange(0, which.Count - 1);
                if (!F("hangs")) { _open.Clear(); _new.Clear(); }
                if (!F("deaf too late")) _silent = "your lieutenant has stopped (" + why + ")";
                return which.Count == 0 ? null : "Your words " + string.Join(" and ", which.Select(w => "\"" + w + "\"")) + " got no answer.";
            }
            public void StopLine(string line) => Put("told", line);

            private void None(string why)
            {
                if (F("vanish")) { _open.Clear(); _new.Clear(); _n = 0; return; }
                IEnumerable<string> which = F("newest named") ? new[] { _open.Concat(_new).Last() } : _open.Concat(_new);
                if (F("one line each")) foreach (string w in which) Put("told", "No answer to \"" + w + "\": " + why + ".");
                else Put("told", "No answer to " + string.Join(" and ", which.Select(w => "\"" + w + "\"")) + ": " + why + ".");
                if (!F("comes back")) _open.Clear();
                _new.Clear();
                if (!F("late counts")) _n = 0;
                if (F("ends orders")) _s.Stop(why);
            }

            public void Tick(double dt)
            {
                if (_s.Over) return;
                _wall += dt;
                string gone = _s.Gone;
                if (gone != null && F("gone for good")) _silent = gone;
                if (gone != null && F("answer beside")) { if (Waiting) None(gone); }
                while (_s.Answer(out BattleReply r)) Came(r);
                gone = _silent ?? _s.Gone;
                if (gone != null)
                {
                    if (F("hangs")) return;
                    if (F("waits for the field") && !_s.There) return;
                    if (Waiting && !(F("still sends") && _silent != null)) None(gone);
                    if (F("again and again") && (_again += dt) > 60) { _again = 0; Put("told", "Still no answer can come: " + gone + "."); }
                    if (!F("still sends") || _s.Gone != null) return;
                }
                if (_new.Count > 0 && _s.There) Send();
                if (F("sends by itself") && _open.Count == 0 && _answers > 0 && _wall > 2) { _wall = 0; _s.Send(new LieutenantWake { Kind = "words", Asks = "answer", Said = "and now?" }); }
                if (_open.Count == 0) return;
                if (!_still && _wall >= 20) { _still = true; if (!F("never says it waits")) Put("aside", "(Still waiting for its answer.)"); }
                if (_wall >= (F("gives up early") ? 120 : 300)) { None("nothing came for 5 minutes"); if (F("given up")) _silent = "it doesn't answer any more"; }
            }

            private void Send()
            {
                if (_open.Count > 0 && _s.T - _at > _s.Old) { Put("told", "No answer to " + string.Join(" and ", _open.Select(w => "\"" + w + "\"")) + ": none came in time."); _open.Clear(); }
                if (_open.Count == 0) _at = _s.T;
                List<string> all = _open.Concat(_new).ToList();
                var wake = new LieutenantWake { Kind = "words", Asks = "answer", T = _s.T, Said = all.Last(), Earlier = all.Count > 1 ? all.Take(all.Count - 1).ToList() : null };
                _n = _s.Send(wake);
                if (F("forgets one")) all = all.Skip(_new.Count - 1).ToList();
                if (F("twice")) _n = _s.Send(new LieutenantWake { Kind = "words", Asks = "answer", T = _s.T, Said = wake.Said, Earlier = wake.Earlier });
                _open.Clear(); _open.AddRange(all); _new.Clear();
                _wall = 0; _still = false;
            }

            private void Came(BattleReply r)
            {
                if (r.Last && (!r.Ok || F("marked last"))) _silent = _silent ?? r.Why ?? "it was its last answer";
                if (r.N == 1 && (F("opening") || (F("opening empty") && r.Ok && (r.Raw ?? "").Contains("\"say\": \"\"")) || (F("opening lost") && !r.Ok))) _silent = "it has stopped";
                if (r.N != _n || (_open.Count == 0 && !F("late counts"))) { if (!(F("any answer") && r.Ok && _open.Count > 0)) return; }
                if (!r.Ok)
                {
                    None(string.IsNullOrEmpty(r.Why) ? "it gave no reason" : r.Why);
                    if (F("one refusal") || (F("five refusals") && ++_refusals == 5)) _silent = "it doesn't answer";
                    return;
                }
                _answers++;
                string say = null;
                try { say = (string)(JToken.Parse(r.Raw ?? "null") as JObject)?["say"]; } catch (Exception) { }
                bool spoke = !string.IsNullOrWhiteSpace(say), old = _s.T - _at > _s.Old, refused = false;
                if (spoke) Put("it", "Lieutenant: " + say);
                if (r.Answer != null && (r.Answer.Leads || r.Answer.Faults.Count > 0))
                {
                    if (old && !F("too old is given")) Put("told", "That took too long, so nothing of it was carried out.");
                    else
                    {
                        MySideTaken t = _s.Take(r.Answer, _at);
                        if (F("given twice")) _s.Take(r.Answer, _at);
                        refused = t.Refused.Count > 0;
                        foreach (string x in t.Refused) Put("told", "Not done: " + x);
                        if (!spoke) foreach (string x in t.Given) Put("told", "Given: " + x);
                    }
                }
                else if (!spoke && !F("says nothing")) Put("told", "It answered, and said nothing.");
                if (F("no order") && r.Answer?.Leads != true || F("orders") && r.Answer?.Leads == true || F("refused") && refused || F("empty") && !spoke || F("late") && _still || F("too old") && old || F("two") && _open.Count > 1 || F("a hundred") && _answers == 100 || F("sounds like an end") && (say ?? "").Contains("has stopped")
                    || F("last inside") && (r.Raw ?? "").Contains("\"last\": true") || F("nothing in it") && r.Answer == null) _silent = "it has stopped";
                if (!F("still awaited")) { if (F("words again")) { _new.AddRange(_open.Take(1)); } _open.Clear(); }
                if (!F("same twice")) _n = 0;
            }
        }

        private static readonly (string fault, string words)[] Faults =
        {
            ("marked last", "is silent after an answer that was marked as the last one"), ("opening", "is silent after any answer to the opening"), ("opening empty", "is silent after an empty answer to the opening"), ("opening lost", "is silent when nothing came to the opening"),
            ("no order", "is silent after an answer without an order"), ("orders", "is silent after an answer with orders"), ("refused", "is silent after something was refused"), ("empty", "is silent after an empty \"say\""), ("nothing in it", "is silent after an answer with nothing in it"),
            ("sounds like an end", "is silent after words that sound like an end"), ("last inside", "is silent after a field \"last\" of the answer's own"), ("late", "is silent after an answer it had to say it waits for"), ("too old", "is silent after an answer that came too late to be carried out"),
            ("given up", "is silent after an answer was given up"), ("two", "is silent after two messages were answered together"), ("one refusal", "is silent after one refusal"), ("five refusals", "is silent after five refusals"), ("a hundred", "is silent after a hundred answers"),
            ("my stop", "is silent after my own stop"), ("told", "is silent after something else code told"), ("gone for good", "stays silent though its program is back"),
            ("twice", "sends each message twice"), ("words again", "sends words again that were answered"), ("comes back", "sends words again after a line that none came"), ("sends by itself", "asks by itself"), ("still awaited", "goes on waiting after the answer"),
            ("forgets one", "forgets one of several messages that went out together"), ("late counts", "carries out what was given up"), ("too old is given", "carries out what is too old"), ("given twice", "gives an answer's orders twice"), ("any answer", "takes any answer for that to my newest words"), ("gives up early", "gives up after two minutes"), ("never says it waits", "never says that it waits"),
            ("vanish", "lets words vanish without a line"), ("newest named", "names only the newest of the words that got no answer"), ("one line each", "says it in a line for each message"), ("again and again", "tells it again every minute"), ("hangs", "goes on waiting when its program is gone"), ("waits for the field", "tells it only when the armies stand there"),
            ("still sends", "sends on though no further answer comes"), ("ends orders", "ends its formations' orders when no answer comes"), ("answer beside", "drops an answer that lies there as the program goes"), ("last answer lost", "drops the answer that came with its stop"), ("deaf too late", "sends on though its stop was told"), ("says nothing", "says nothing about an empty answer"),
        };

        /// <summary>All groups on the faultless talk of my own, which has to pass them all, and on each with a fault, which has to fail somewhere.</summary>
        public static void Bite(string root, Action<bool, string> check)
        {
            List<string> Fails(string fault, Dictionary<string, HashSet<string>> groups)
            {
                var failed = new List<string>();
                string group = null;
                var bench = new LieutenantAnswers(s => new Made(s, fault), (ok, what) => { if (ok) return; failed.Add(what); if (groups == null) return; if (!groups.TryGetValue(group, out HashSet<string> by)) groups[group] = by = new HashSet<string>(); by.Add(fault); });
                foreach (Action part in bench.Parts) { group = part.Method.Name; bench.Try(part); }
                return failed;
            }
            List<string> none = Fails(null, null);
            check(none.Count == 0, "contract, these checks: a talk of my own, made as the entries say, passes them all (" + (none.Count == 0 ? "all of them" : none.Count + " fail: " + string.Join(" | ", none.Take(3))) + ")");
            var noticed = new Dictionary<string, HashSet<string>>();
            foreach (var (fault, words) in Faults)
            {
                List<string> by = Fails(fault, noticed);
                check(by.Count > 0, "contract, these checks: a lieutenant that " + words + " is noticed (" + by.Count + " fail" + (by.Count == 0 ? "" : ", in " + string.Join(", ", noticed.Where(g => g.Value.Contains(fault)).Select(g => g.Key))) + ")");
            }
            foreach (Action part in new LieutenantAnswers(s => null, null).Parts)
            {
                noticed.TryGetValue(part.Method.Name, out HashSet<string> of);
                check(of != null, "contract, these checks: the group " + part.Method.Name + " notices at least one fault (" + (of == null ? "none" : of.Count + ": " + string.Join(", ", of.Take(6))) + ")");
            }
            // the files: one good, one that goes silent after an empty "say", one that takes a refusal for the end
            foreach (string fault in new[] { null, "empty", "one refusal", "twice" })
            {
                int fails = 0;
                var bench = new LieutenantAnswers(s => new Made(s, fault), (ok, what) => { if (!ok) fails++; });
                bench.Try(() => bench.Files(Path.Combine(root, fault ?? "none")));
                check(fault == null ? fails == 0 : fails > 0, "contract, these checks: the group Files " + (fault == null ? "passes my own talk without a fault" : "notices one with the fault \"" + fault + "\"") + " (" + fails + " fail)");
            }
        }
    }

    /// <summary>The same through the box: Enter, my words, Enter; and what I read in the game's own chat. The battle is the game's type, bare; the screen and the clock are made up.</summary>
    internal sealed class LieutenantAnswersBox : MarshalByRefObject
    {
        private readonly List<string> _lines = new List<string>();
        public override object InitializeLifetimeService() => null;
        private void Check(bool ok, string what) => _lines.Add((ok ? "+" : "-") + what);

        public string[] Run()
        {
            InstalledGame.Find();
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            try { InTheBox(); }
            catch (Exception e) { Check(false, "contract: the box ran to its end without an exception (" + (e.InnerException ?? e).ToString().Replace("\r\n", " | ") + ")"); }
            return _lines.ToArray();
        }
        [MethodImpl(MethodImplOptions.NoInlining)] private void InTheBox() => new Bench(Check).Run();

        private sealed class Screen : ILieutenantBoxScreen
        {
            public Mission On;
            public bool PressEnter, EnterInBox;
            public readonly List<string> Said = new List<string>();
            public Mission Battle => On;
            public bool EnterInBattle => PressEnter;
            public bool Standing => true;
            public void Show(LieutenantBattleVM box) { }
            public void Hide() { }
            public bool HasKeyboard => true;
            public bool Esc => false;
            public bool Enter => EnterInBox;
            public void Still(bool on) { }
            public void LetGo() { }
            public void Follow(bool grown) { }
            public void Say(string line, uint colour) => Said.Add(line);
            public double[] View => null;
        }

        private sealed class Bench
        {
            private const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            private readonly Action<bool, string> _check;
            private AnswersSide _side;
            private Screen _screen;
            private double _now = 1000;
            private int _words, _answers;
            public Bench(Action<bool, string> check) { _check = check; }

            private void Begin(AnswersSide side = null)
            {
                BattlePace.StillOpen = null;
                LieutenantBattle.Reset(); LieutenantBattleBox.Reset(); BattlePace.Off();
                BattlePace.StillOpen = () => LieutenantBattleBox.IsOpen;
                var m = (Mission)FormatterServices.GetUninitializedObject(typeof(Mission));
                FieldInfo f = typeof(Mission).GetField("_timeSpeedRequests", All);
                f.SetValue(m, Activator.CreateInstance(f.FieldType));
                typeof(Mission).GetField("_current", All).SetValue(null, m);
                _screen = new Screen { On = m };
                _side = side ?? new AnswersSide();
                LieutenantBattleBox.Screen = _screen;
                LieutenantBattleBox.Now = () => _now;
                LieutenantBattle.Opened(_side);
                Frames(5);
            }
            /// <summary>Frames as the game would have them: the battle's own first, then the box's, then the guard over the pace.</summary>
            private void Frames(int n) { for (; n > 0; n--) { _now += 0.05; _side.Clock += 0.05; LieutenantBattle.Tick(0.05f); LieutenantBattleBox.Frame(); _screen.PressEnter = _screen.EnterInBox = false; BattlePace.Guard(); } }
            private string Tail(int from) => _screen.Said.Count <= from ? "nothing in the chat" : string.Join(" / ", _screen.Said.Skip(from));

            /// <summary>Enter, my words, Enter. Null when the box took them.</summary>
            private string Type(out string words)
            {
                words = "word " + (++_words).ToString("000", CultureInfo.InvariantCulture);
                _screen.PressEnter = true;
                Frames(3);
                if (!LieutenantBattleBox.IsOpen) return "Enter opened no box";
                LieutenantBattleBox.Data.InputText = words;
                _screen.EnterInBox = true;
                Frames(10);
                return LieutenantBattleBox.IsOpen ? "the box stayed open" : null;
            }
            private string Answer(NormalAnswer how, bool last)
            {
                string says = "reply " + (++_answers).ToString("000", CultureInfo.InvariantCulture);
                _side.Replies.Enqueue(how.Reply(_side.LastN, says, last));
                Frames(10);
                return says;
            }
            /// <summary>I type three messages one after the other, and each is answered. Null when each went out once and its answer stood in the chat once.</summary>
            private string Hears()
            {
                for (int i = 0; i < 3; i++)
                {
                    int sent = _side.Sent.Count;
                    string e = Type(out string w);
                    if (e != null) return e;
                    if (!LieutenantBattle.Talks) return "I can't talk to it any more";
                    if (_side.Sent.Count != sent + 1 || _side.Sent.Last().Said != w || _side.Sent.Last().Earlier != null) return "\"" + w + "\" was sent " + _side.Sent.Skip(sent).Count(x => x.Said == w) + " times, in " + (_side.Sent.Count - sent) + " messages; " + Tail(0);
                    string says = Answer(NormalAnswer.Ordering, false);
                    if (_screen.Said.Count(l => l.Contains(says)) != 1 || _side.Gave(says) != 1) return "its answer was said " + _screen.Said.Count(l => l.Contains(says)) + " times and given " + _side.Gave(says) + " times";
                }
                return null;
            }

            public void Run()
            {
                foreach (NormalAnswer how in NormalAnswer.All)
                    foreach (bool last in new[] { false, true })
                        foreach (bool opening in new[] { false, true })
                        {
                            Begin();
                            string e = opening ? null : Type(out _);
                            Answer(how, last);
                            string wrong = e ?? Hears();
                            _check(wrong == null && _side.Stops.Count == 0, "battle-lieutenant.words-answered: typed in the box: it answered " + (opening ? "the opening" : "me") + " with " + how.Name + (last ? ", marked as the last one" : "") + ": Enter opens the box again, my next words are sent, once, and I read their answer once (" + (wrong ?? (_side.Stops.Count == 0 ? "so it is" : "its orders were ended")) + ")");
                        }
                Gone();
                Given();
                OurError();
            }

            private void Gone()
            {
                const string plan = "the Claude plan is used to 90 percent (its week), and the agent stops at 90", away = "its program has stopped";
                foreach (bool good in new[] { true, false })
                {
                    string reason = good ? plan : away, when = good ? "no further answer comes in this battle" : "its program is gone";
                    Begin();
                    string e = Type(out string w);
                    if (good) _side.Replies.Enqueue(new BattleReply { N = _side.LastN, Ok = false, Why = reason, Last = true }); else _side.IsGone = reason;
                    Frames(20 * 60);
                    int told = _screen.Said.Count(l => l.Contains(reason));
                    _check(e == null && told == 1 && _screen.Said.Count == 1 && _screen.Said[0].Contains(w), "battle-lieutenant.words-answered: typed in the box: " + when + ": in the chat I read once that none comes to my words, and why (" + (e ?? Tail(0)) + ")");
                    string wrong = null;
                    for (int i = 0; i < 3 && wrong == null; i++)
                    {
                        int sent = _side.Sent.Count, said = _screen.Said.Count;
                        wrong = Type(out string x);
                        if (wrong != null) break;
                        Frames(20);
                        if (_side.Sent.Count != sent) wrong = "\"" + x + "\" was sent all the same";
                        else if (_screen.Said.Count != said + 1 || !_screen.Said.Last().Contains(reason)) wrong = "\"" + x + "\": " + Tail(said);
                    }
                    _check(wrong == null, (good ? "battle-safety.stop-my-words" : "battle-lieutenant.words-answered") + ": typed in the box: " + when + ": I can still type, it isn't sent, and a line in the chat says at once why (" + (wrong ?? "so it is") + ")");
                    _check(_side.Stops.Count == 0, "battle-lieutenant.no-answer: typed in the box: " + when + ": its formations keep their orders (" + _side.Stops.Count + " stops)");
                    if (good) continue;
                    _side.IsGone = null;
                    Frames(20);
                    wrong = Hears();
                    _check(wrong == null, "contract, my side (\"why no answer can come now\"): typed in the box: its program is back: it hears me again (" + (wrong ?? "so it is") + ")");
                }
            }

            private void Given()
            {
                Begin(new AnswersSide { AtOld = 600 });
                string e = Type(out string w);
                Frames(20 * 302);
                List<string> none = _screen.Said.Where(l => l.Contains(w) && l.IndexOf("wait", StringComparison.OrdinalIgnoreCase) < 0).ToList();
                string wrong = e ?? Hears();
                _check(none.Count == 1, "battle-lieutenant.given-up-after: typed in the box: no answer for 300 s: I read once that none came (" + Tail(0) + ")");
                _check(wrong == null, "battle-lieutenant.given-up-after: typed in the box: and what I type then is sent, once, and answered (" + (wrong ?? "so it is") + ")");
            }

            /// <summary>Our own code fails while my words wait. That ends the talk, but not without a word.</summary>
            private void OurError()
            {
                Begin();
                string e = Type(out _);
                var shown = new List<string>();   // the module's other way to the screen
                Action<InformationMessage> hears = m => shown.Add(m.Information ?? "");
                InformationManager.DisplayMessageInternal += hears;
                try { LieutenantBattle.Broke("made up"); Frames(40); }
                finally { InformationManager.DisplayMessageInternal -= hears; }
                shown.AddRange(_screen.Said);
                _check(e == null && shown.Any(l => !string.IsNullOrWhiteSpace(l)) && _side.Stops.Count == 1, "battle-lieutenant.our-error: typed in the box: our own code fails while my words wait: a line on the screen says so, and its orders end, once (" + (e ?? (shown.Count == 0 ? "no line" : string.Join(" / ", shown))) + "; " + _side.Stops.Count + " stops)");
            }
        }
    }
}
