using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Serialization;
using BannerlordAgents;
using BannerlordAgents.Battle;
using TaleWorlds.MountAndBlade;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// The unit lieutenant-in-battle (ontology/contracts/lieutenant-battle.md and battle-lieutenant.md): my words in a battle and their answers, the box I type in, and the battle's speed while I write. Written from the
        /// entries and the contracts alone; each check begins with the id of the entry it tests, or with "contract". My side of the battle, the screen and the clock are made up here; the battle is the game's own type,
        /// bare, so all of it runs in a domain of its own that finds the game's DLLs in the install (read only, no game started).
        /// </summary>
        private static void LieutenantBattleUnitTests(string root)
        {
            AppDomain own = AppDomain.CreateDomain("my lieutenant in a battle", null, AppDomain.CurrentDomain.SetupInformation);
            try
            {
                var bench = (LieutenantBattleUnit)own.CreateInstanceAndUnwrap(typeof(LieutenantBattleUnit).Assembly.FullName, typeof(LieutenantBattleUnit).FullName);
                foreach (string line in bench.Run(Path.Combine(root, "lieutenant-battle"))) Check(line[0] == '+', line.Substring(1));
            }
            finally { AppDomain.Unload(own); }
        }
    }

    internal sealed class LieutenantBattleUnit : MarshalByRefObject
    {
        private readonly List<string> _lines = new List<string>();
        public override object InitializeLifetimeService() => null;

        public string[] Run(string dir)
        {
            InstalledGame.Find();
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            Pace(); Talk(); Box();
            return _lines.ToArray();
        }

        [MethodImpl(MethodImplOptions.NoInlining)] private void Pace() => Parts(new PaceBench(Check).Parts);
        [MethodImpl(MethodImplOptions.NoInlining)] private void Talk() => Parts(new TalkBench(Check).Parts);
        [MethodImpl(MethodImplOptions.NoInlining)] private void Box() => Parts(new BoxBench(Check).Parts);

        private void Parts(Action[] parts)
        {
            foreach (Action part in parts)
                try { part(); }
                catch (Exception e) { Check(false, "contract: " + part.Method.Name + " ran to its end without an exception (" + (e.InnerException ?? e).ToString().Replace("\r\n", " | ") + ")"); }
        }

        private void Check(bool ok, string what) => _lines.Add((ok ? "+" : "-") + what);

        // ---------- the battle, bare ----------

        private const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        /// <summary>A battle that knows nothing but the wishes for a slower one, which is all that is asked of it here.</summary>
        private static Mission NewBattle()
        {
            var m = (Mission)FormatterServices.GetUninitializedObject(typeof(Mission));
            FieldInfo f = typeof(Mission).GetField("_timeSpeedRequests", All);
            f.SetValue(m, Activator.CreateInstance(f.FieldType));
            return m;
        }
        private static void OnScreen(Mission m) => typeof(Mission).GetField("_current", All).SetValue(null, m);

        /// <summary>The wishes for a slower battle that stand: the number of each and the speed.</summary>
        private static List<(int number, double speed)> Wishes(Mission m)
        {
            var l = new List<(int, double)>();
            foreach (Mission.TimeSpeedRequest r in (IEnumerable)typeof(Mission).GetField("_timeSpeedRequests", All).GetValue(m)) l.Add((r.RequestID, r.RequestedTimeSpeed));
            return l;
        }
        private static double Speed(Mission m) => Wishes(m).Select(w => w.speed).Concat(new[] { 1.0 }).Min();
        private static string Said(Mission m) => Wishes(m).Count == 0 ? "no wish" : string.Join(", ", Wishes(m).Select(w => w.number + " wants " + w.speed.ToString("0.##", CultureInfo.InvariantCulture)));

        // ---------- the battle's speed ----------

        private sealed class PaceBench
        {
            private readonly Action<bool, string> _check;
            public PaceBench(Action<bool, string> check) { _check = check; }
            public Action[] Parts => new Action[] { SlowsAndGoesBack, TwiceOn, OthersWishes, NothingOn, AnotherBattle, Taken, Guarded, FullSpeed, OddSpeeds };

            private static Mission Fresh() { BattlePace.Off(); Mission m = NewBattle(); OnScreen(m); BattlePace.StillOpen = () => true; return m; }

            private void SlowsAndGoesBack()
            {
                Mission m = Fresh();
                BattlePace.On(m, 0.25);
                bool slow = Math.Abs(Speed(m) - 0.25) < 0.001 && BattlePace.Slowed;
                BattlePace.Off();
                _check(slow && Wishes(m).Count == 0 && !BattlePace.Slowed, "battle-lieutenant.while-i-write: the battle runs at a quarter while I write, and at full speed again afterwards (" + (slow ? "" : "it never slowed; ") + Said(m) + ")");
                BattlePace.On(m, 0.4);
                _check(Math.Abs(Speed(m) - 0.4) < 0.001, "battle-lieutenant.pace: at the part of its speed that I set (" + Said(m) + ")");
                BattlePace.Off();
                // the numbers the game's own parts use: the cheat, the wheel of cheers, the two order menus
                _check(!new[] { 1121, 813, 624, 864, 0, -1 }.Contains(BattlePace.Number), "battle-lieutenant.lowest-speed: our wish has a number of its own, none the game uses (" + BattlePace.Number + ")");
            }

            private void TwiceOn()
            {
                Mission m = Fresh();
                for (int i = 0; i < 50; i++) BattlePace.On(m, 0.25);
                int wishes = Wishes(m).Count;
                BattlePace.Off();
                _check(wishes == 1 && Wishes(m).Count == 0, "battle-lieutenant.pace-goes-back: wished for fifty times, one wish stands, and once taken back none is left (" + wishes + "; " + Said(m) + ")");
                BattlePace.On(m, 0.25); BattlePace.On(m, 0.5); BattlePace.Off();
                _check(Wishes(m).Count == 0, "battle-lieutenant.pace-goes-back: also when the two were for different speeds (" + Said(m) + ")");
            }

            private void OthersWishes()
            {
                Mission m = Fresh();
                m.AddTimeSpeedRequest(new Mission.TimeSpeedRequest(0.25f, 864));   // I hold the order menu open
                BattlePace.On(m, 0.25);
                m.AddTimeSpeedRequest(new Mission.TimeSpeedRequest(0.5f, 7001));   // another mod
                BattlePace.Off();
                _check(Wishes(m).Select(w => w.number).OrderBy(n => n).SequenceEqual(new[] { 864, 7001 }), "battle-lieutenant.lowest-speed: only our own wish is taken back; the order menu's and another mod's stay (" + Said(m) + ")");
                BattlePace.Off(); BattlePace.Guard(); BattlePace.Off();
                _check(Wishes(m).Count == 2, "battle-lieutenant.lowest-speed: however often it is taken back (" + Said(m) + ")");
            }

            private void NothingOn()
            {
                Mission m = Fresh();
                Exception was = null;
                try { BattlePace.Off(); BattlePace.Off(); BattlePace.Guard(); BattlePace.On(null, 0.25); BattlePace.Off(); OnScreen(null); BattlePace.Guard(); BattlePace.Off(); } catch (Exception e) { was = e; }
                _check(was == null && Wishes(m).Count == 0, "contract, the pace: Off never throws: with nothing on, twice, without a battle (" + (was?.GetType().Name ?? "nothing thrown") + ")");
            }

            private void AnotherBattle()
            {
                Mission first = Fresh();
                BattlePace.On(first, 0.25);
                Mission next = NewBattle();
                OnScreen(next);
                Exception was = null;
                try { BattlePace.Off(); } catch (Exception e) { was = e; }
                _check(was == null && Wishes(next).Count == 0 && !BattlePace.Slowed, "battle-lieutenant.pace-goes-back: another battle is on the screen: Off throws nothing and leaves nothing behind (" + (was?.GetType().Name ?? "nothing thrown") + "; " + Said(next) + ")");
                first = Fresh();
                BattlePace.On(first, 0.25);
                OnScreen(next);
                BattlePace.On(next, 0.25);
                BattlePace.Off();
                _check(Wishes(next).Count == 0 && Wishes(first).Count == 0 && !BattlePace.Slowed, "battle-lieutenant.pace-goes-back: slowed in one battle and then in the next: once taken back both run at full speed (" + Said(first) + "; " + Said(next) + ")");
            }

            private void Taken()
            {
                Mission m = Fresh();
                BattlePace.On(m, 0.25);
                m.RemoveTimeSpeedRequest(BattlePace.Number);   // somebody took it away
                Exception was = null;
                try { BattlePace.Off(); } catch (Exception e) { was = e; }
                _check(was == null && !BattlePace.Slowed, "contract, the pace: our wish is gone already: Off throws nothing (" + (was?.GetType().Name ?? "nothing thrown") + ")");
                BattlePace.On(m, 0.25);
                _check(Wishes(m).Count == 1, "battle-lieutenant.while-i-write: and the next time I write the battle slows again (" + Said(m) + ")");
                BattlePace.Off();
            }

            /// <summary>The box is gone without a word, or the battle is.</summary>
            private void Guarded()
            {
                Mission m = Fresh();
                BattlePace.On(m, 0.25);
                for (int i = 0; i < 20; i++) BattlePace.Guard();
                bool held = Wishes(m).Count == 1;
                BattlePace.StillOpen = () => false;
                BattlePace.Guard(); BattlePace.Guard();
                _check(held && Wishes(m).Count == 0 && !BattlePace.Slowed, "battle-lieutenant.pace-goes-back: as long as the box is open the battle stays slow; a box that is gone without a word lets it go at the next look (" + (held ? "" : "it let go too early; ") + Said(m) + ")");
                m = Fresh();
                BattlePace.On(m, 0.25);
                BattlePace.StillOpen = () => throw new InvalidOperationException("made up");
                Exception was = null;
                try { BattlePace.Guard(); BattlePace.Guard(); } catch (Exception e) { was = e; }
                _check(was == null && Wishes(m).Count == 0, "battle-lieutenant.pace-goes-back: when it can't even be asked whether the box is open, the battle goes back to full speed (" + (was?.GetType().Name ?? "nothing thrown") + "; " + Said(m) + ")");
                m = Fresh();
                BattlePace.On(m, 0.25);
                OnScreen(NewBattle());
                BattlePace.Guard();
                _check(!BattlePace.Slowed && Wishes(m).Count == 0, "battle-lieutenant.pace-goes-back: in another battle at once (" + Said(m) + ")");
                m = Fresh();
                BattlePace.On(m, 0.25);
                OnScreen(null);
                BattlePace.Guard();
                _check(!BattlePace.Slowed, "battle-lieutenant.pace-goes-back: and with none on the screen any more, as after a load");
                _check(BattlePace.Longest > 0 && BattlePace.Longest <= 300, "contract, the pace: it has a longest time, whatever the box says (" + BattlePace.Longest + " s)");
            }

            private void FullSpeed()
            {
                Mission m = Fresh();
                BattlePace.On(m, 1);
                bool none = Speed(m) == 1;
                BattlePace.On(m, 0.25); BattlePace.On(m, 1);
                _check(none && Speed(m) == 1, "battle-lieutenant.pace: set to 1, the battle runs on at full speed while I write, also when it was slower before (" + Said(m) + ")");
                BattlePace.Off();
                _check(Wishes(m).Count == 0, "battle-lieutenant.pace: and nothing is left of it (" + Said(m) + ")");
            }

            private void OddSpeeds()
            {
                foreach (double odd in new[] { 0, -1, 0.01, double.NaN, double.PositiveInfinity, double.NegativeInfinity })
                {
                    Mission m = Fresh();
                    BattlePace.On(m, odd);
                    double s = Speed(m);
                    BattlePace.Off();
                    _check(!double.IsNaN(s) && s >= 0.0999 && s <= 1 && Wishes(m).Count == 0, "battle-lieutenant.pace: a speed of " + odd.ToString(CultureInfo.InvariantCulture) + " never stops the battle or tears it along (" + s.ToString("0.##", CultureInfo.InvariantCulture) + ")");
                }
            }
        }

        // ---------- my side of the battle, made up ----------

        private sealed class Side : IMySide
        {
            public string Breaks;                       // this member throws when it is used
            public readonly List<string> Used = new List<string>();
            public readonly List<(LieutenantWake wake, double t)> Sent = new List<(LieutenantWake, double)>();
            public readonly Queue<BattleReply> Replies = new Queue<BattleReply>();
            public readonly List<(BattleAnswer answer, double wordsAt, double t)> Taken = new List<(BattleAnswer, double, double)>();
            public readonly List<List<string>> MarkedNow = new List<List<string>>();
            public readonly List<(string words, string spot, bool right)> Wrongs = new List<(string, string, bool)>();
            public readonly List<string> Stops = new List<string>();
            public MySideTaken Gives = new MySideTaken { Given = new List<string> { "archers: go to spot 2" }, Refused = new List<string>(), Any = true };
            public double Clock = 100, AtPace = 0.25, AtOld = 60;
            public MyLevel At = MyLevel.Orders;
            public bool IsThere = true, Fights = true, IsOver;
            public string IsGone;
            private int _n;

            private T Use<T>(T v, [CallerMemberName] string what = null) { Used.Add(what); if (Breaks == what) throw new InvalidOperationException("made up: " + what); return v; }

            public MyLevel Level => Use(At);
            public double Pace => Use(AtPace);
            public double Old => Use(AtOld);
            public bool There => Use(IsThere);
            public bool Fight => Use(Fights);
            public bool Over => Use(IsOver);
            public double T => Use(Clock);
            public BattleAbout About => Use(new BattleAbout { Kind = "field battle", Side = "attacker", Realm = "Gondor" });
            public BattleFrameOfReference Frame => Use(IsThere ? new BattleFrameOfReference { X = 100, Y = 200, Ax = 0, Ay = 1 } : null);
            public BannerlordAgents.Battle.BattleGround Ground => Use(IsThere ? new BannerlordAgents.Battle.BattleGround { Scene = "made_up" } : null);
            /// <summary>The field as it stands, when it has one.</summary>
            public Func<BattleMoment> Field;
            public BattleMoment Moment(bool full) => Use(Field?.Invoke() ?? new BattleMoment { T = Clock, Own = new List<BattleFormation>(), Theirs = new List<BattleFormation>() });
            public List<string> Given => Use(new List<string> { "archers" });
            public List<string> Became = new List<string>();
            public List<string> Since() { List<string> l = Became; Became = new List<string>(); return Use(l); }
            public List<string> Marks => Use(new List<string>());
            public Dictionary<string, int> Numbers = new Dictionary<string, int>();
            public IReadOnlyDictionary<string, int> Groups => Use(Numbers);
            public string[] Keys => Use(new[] { "B", "P", "M", "C" });
            public string Gone => Use(IsGone);
            public int Send(BattleWake w) { Use(0); Sent.Add((w as LieutenantWake, Clock)); w.N = ++_n; w.Battle = "20261225-150000"; return _n; }
            public bool Answer(out BattleReply r) { r = null; Use(0); if (Replies.Count == 0) return false; r = Replies.Dequeue(); return true; }
            public MySideTaken Take(BattleAnswer a, double wordsAt) { Use(0); Taken.Add((a, wordsAt, Clock)); return Gives; }
            /// <summary>The names this field doesn't know, of those that are to be marked.</summary>
            public Func<string, bool> Strange = name => false;
            public List<string> Mark(List<string> names) { Use(0); MarkedNow.Add(names); return names.Where(Strange).ToList(); }
            public string Wrong(string words, string spot, bool right) { Use(0); Wrongs.Add((words, spot, right)); return "note-1"; }
            public void Stop(string why) { Use(0); Stops.Add(why); }

            /// <summary>An answer to the wake of that number, written with ' for ".</summary>
            public void Says(int n, string json) { json = json.Replace('\'', '"'); Replies.Enqueue(new BattleReply { N = n, Ok = true, Seconds = 8, Raw = json, Answer = BattleAnswers.Read(json, mine: true) }); }
            public void Fails(int n, string why) => Replies.Enqueue(new BattleReply { N = n, Ok = false, Why = why });
            public List<LieutenantWake> Words => Sent.Where(s => s.wake?.Kind == "words").Select(s => s.wake).ToList();
            public int LastN => _n;
        }

        // ---------- my words and their answers ----------

        private sealed class TalkBench
        {
            private readonly Action<bool, string> _check;
            public TalkBench(Action<bool, string> check) { _check = check; }
            public Action[] Parts => new Action[]
            {
                Opens, SentAndAnswered, WordsAtTheirTime, TooOld, TwiceWritten, OlderAnswerAlone, OverHandBetween, OldWordsStay, NoneComes, LateAfterNone, ProgramGone, Failed, NothingUnasked, ToldLines, Waits, MarksAndNotes, WarWords, WithoutSay, RefusedSaid,
                EmptyWords, AfterTheEnd, WhatBecame, NoMoreAnswers, UnsentAtTheEnd, Written, LooksFrom, Reports, StrangeAnswers, MyNumbersInLines, InTheChat, OutOfShown,
                ChangesTold, ChangesUnanswered, ChangesLate, ChangesThrownAway, ChangesHidden, ChangesByChance
            };

            private static LieutenantBattleTalk New(Side s, string war = "The war stands well.") { var t = new LieutenantBattleTalk(s, war); t.Open(); return t; }
            /// <summary>Time passes: seconds by the clock on the wall, and the battle's own at so much of it.</summary>
            private static void Pass(Side s, LieutenantBattleTalk t, double seconds, double pace = 1, double step = 0.1) { for (double x = 0; x < seconds - 1e-9; x += step) { s.Clock += step * pace; t.Tick(step); } }
            /// <summary>I press Enter: the words are written down, and go out in the battle's next frame.</summary>
            private static void Say(LieutenantBattleTalk t, string words) { t.Says(words); t.Tick(0.001); }
            private static string Lines(IEnumerable<LieutenantBattleTalk.Line> l) => l == null ? "null" : l.Any() ? string.Join(" / ", l.Select(x => x.Kind + ": " + x.Text)) : "nothing";
            private static bool Has(IEnumerable<LieutenantBattleTalk.Line> l, string words, string kind = null) => l != null && l.Any(x => x.Text != null && x.Text.IndexOf(words, StringComparison.OrdinalIgnoreCase) >= 0 && (kind == null || x.Kind == kind));
            private static int Count(IEnumerable<LieutenantBattleTalk.Line> l, string words) => l.Count(x => x.Text != null && x.Text.IndexOf(words, StringComparison.OrdinalIgnoreCase) >= 0);

            private void Opens()
            {
                foreach (MyLevel level in new[] { MyLevel.Talk, MyLevel.Orders })
                {
                    var s = new Side { At = level, IsThere = false, Fights = false };
                    LieutenantBattleTalk t = New(s, "Gondor holds Osgiliath.");
                    LieutenantWake w = s.Sent.FirstOrDefault().wake;
                    _check(s.Sent.Count == 1 && w?.Kind == "opening" && w.Asks == "nothing" && w.War == "Gondor holds Osgiliath." && w.Level == (level == MyLevel.Talk ? "talk" : "orders") && w.About?.Realm == "Gondor" && w.Said == null,
                           "battle-lieutenant.own-talk: while the battle loads its conversation begins with how the war stands and who fights, and asks nothing (" + s.Sent.Count + " sent: " + w?.Kind + ", " + w?.Asks + ", " + w?.War + ", " + w?.Level + ")");
                    Pass(s, t, 30);
                    _check(s.Sent.Count == 1 && s.Taken.Count == 0 && t.Shown.Count == 0 && !t.Waiting && string.IsNullOrEmpty(t.Status), "battle-lieutenant.own-talk: nothing comes of it by itself (" + s.Sent.Count + " sent; shown " + Lines(t.Shown) + ")");
                }
            }

            private void SentAndAnswered()
            {
                var s = new Side();
                LieutenantBattleTalk t = New(s);
                Say(t, "Archers to where they see their infantry");
                LieutenantWake w = s.Words.LastOrDefault();
                _check(s.Words.Count == 1 && w.Asks == "answer" && w.Said == "Archers to where they see their infantry" && w.Earlier == null && w.Fight == true && w.Level == "orders" && w.Given != null && w.Given.SequenceEqual(new[] { "archers" }) && w.Moment != null && t.Waiting,
                       "contract, my words: they go out at once, as I wrote them, with whom it has and whether the fight has begun (" + w?.Said + "; " + w?.Asks + "; " + w?.Level + ")");
                Pass(s, t, 8);
                s.Says(s.LastN, "{'say': 'Archers to spot 2, they see 41 of 48.', 'orders': [{'formation': 'archers', 'do': 'go', 'at': 'spot 2'}]}");
                Pass(s, t, 0.2);
                _check(s.Taken.Count == 1 && s.Taken[0].answer.Orders.Count == 1 && !t.Waiting && Has(t.Shown, "Archers to spot 2, they see 41 of 48."), "battle-lieutenant.at-once: its answer is carried out in the frame it comes, and I read how it understood me (" + s.Taken.Count + " taken; shown " + Lines(t.Shown) + ")");
                Pass(s, t, 60);
                _check(Count(t.Shown, "Archers to spot 2") == 1, "contract, what is said to me: as long as nobody has said it, it waits, however long (" + Lines(t.Shown) + ")");
                List<LieutenantBattleTalk.Line> now = t.TakeShown();
                _check(Count(now, "Archers to spot 2") == 1 && !now.Any(l => l.Kind == "me") && now.All(l => l.Chat), "contract, the talk: TakeShown gives what is to be said, and my own words aren't (" + Lines(now) + ")");
                Pass(s, t, 60);
                _check(s.Taken.Count == 1 && !Has(t.Shown, "Archers to spot 2") && Has(t.Lines, "Archers to spot 2") && Has(t.Lines, "Archers to where they see their infantry", "me"), "contract, the talk: once taken it isn't to be said again, and stays in the box under my words (to be said " + Lines(t.Shown) + "; in the box " + Lines(t.Lines) + ")");
                _check(s.Words.Count == 1, "battle-lieutenant.not-unasked: and no further question goes to Claude (" + s.Words.Count + ")");
            }

            private void WordsAtTheirTime()
            {
                var s = new Side { Clock = 100 };
                LieutenantBattleTalk t = New(s);
                Pass(s, t, 10);
                double sent = s.Clock;
                Say(t, "Cavalry back");
                Pass(s, t, 20);
                s.Says(s.LastN, "{'say': 'Back they go.', 'orders': [{'formation': 'cavalry', 'do': 'fall back'}]}");
                Pass(s, t, 0.5);
                _check(s.Taken.Count == 1 && Math.Abs(s.Taken[0].wordsAt - sent) < 0.001, "battle-lieutenant.older-words: with the answer goes the moment I sent my words, not the one it came at (" + (s.Taken.Count == 0 ? "never taken" : s.Taken[0].wordsAt.ToString("0.0", CultureInfo.InvariantCulture)) + ", sent at " + sent.ToString("0.0", CultureInfo.InvariantCulture) + ")");
            }

            private void TooOld()
            {
                foreach (var (after, may) in new[] { (59.0, true), (60.0, true), (60.5, false), (90.0, false) })
                {
                    var s = new Side { Clock = 100 };
                    LieutenantBattleTalk t = New(s);
                    Say(t, "Charge");
                    s.Says(s.LastN, "{'say': 'They charge.', 'orders': [{'formation': 'cavalry', 'do': 'charge'}]}");
                    s.Clock = 100 + after;   // the frame in which it comes
                    t.Tick(0.1);
                    _check(s.Taken.Count == (may ? 1 : 0) && (may || t.Lines.Count(l => l.Kind == "told") >= 1), "battle-lieutenant.answer-old: an answer " + after.ToString(CultureInfo.InvariantCulture) + " s after my words, by the battle's own time, " + (may ? "is carried out" : "is only shown, and I am told that it came too late") + " (" + s.Taken.Count + " taken; " + Lines(t.Lines) + ")");
                }
                // the battle runs at a quarter: a minute and a half on the wall is not old
                var slow = new Side { Clock = 100 };
                LieutenantBattleTalk u = New(slow);
                Say(u, "Charge");
                Pass(slow, u, 100, 0.25);
                slow.Says(slow.LastN, "{'say': 'They charge.', 'orders': [{'formation': 'cavalry', 'do': 'charge'}]}");
                Pass(slow, u, 0.2, 0.25);
                _check(slow.Taken.Count == 1, "battle-lieutenant.answer-old: by the battle's own time: 100 s on the wall are 25 s of a battle at a quarter (" + slow.Taken.Count + " taken)");
            }

            private void TwiceWritten()
            {
                var s = new Side { Clock = 100 };
                LieutenantBattleTalk t = New(s);
                Say(t, "Archers to the hill");
                int first = s.LastN;
                Pass(s, t, 5);
                Say(t, "No, to the wood");
                int second = s.LastN;
                LieutenantWake w = s.Words.Last();
                _check(s.Words.Count == 2 && w.Said == "No, to the wood" && w.Earlier != null && w.Earlier.SequenceEqual(new[] { "Archers to the hill" }), "battle-lieutenant.newer-words: I write again before its answer: both go to it together, the older one as such (" + w.Said + "; earlier " + (w.Earlier == null ? "none" : string.Join(", ", w.Earlier)) + ")");
                s.Fails(first, "overtaken");
                Pass(s, t, 1);
                _check(s.Taken.Count == 0 && t.Lines.All(l => l.Kind == "me"), "battle-lieutenant.newer-words: the older question is given up without a word (" + Lines(t.Lines) + ")");
                s.Says(second, "{'say': 'To the wood.', 'orders': [{'formation': 'archers', 'do': 'go', 'at': [10, 80]}]}");
                Pass(s, t, 1);
                _check(s.Taken.Count == 1 && Has(t.Shown, "To the wood.") && !t.Waiting, "battle-lieutenant.newer-words: one answer for both, carried out (" + s.Taken.Count + "; " + Lines(t.Lines) + ")");
                Say(t, "Good");
                _check(s.Words.Last().Earlier == null, "battle-lieutenant.newer-words: what is answered doesn't go along again");
                Pass(s, t, 1);
                Say(t, "Now the cavalry"); Say(t, "And the infantry");
                _check(s.Words.Last().Earlier != null && s.Words.Last().Earlier.SequenceEqual(new[] { "Good", "Now the cavalry" }), "battle-lieutenant.newer-words: several in their order (" + (s.Words.Last().Earlier == null ? "none" : string.Join(" / ", s.Words.Last().Earlier)) + ")");
            }

            private void OlderAnswerAlone()
            {
                var s = new Side { Clock = 100 };
                LieutenantBattleTalk t = New(s);
                Say(t, "Archers to the hill");
                int first = s.LastN;
                Pass(s, t, 5);
                Say(t, "No, to the wood");
                s.Says(first, "{'say': 'To the hill.', 'orders': [{'formation': 'archers', 'do': 'go', 'at': [10, 80]}], 'mark': ['spot 1'], 'wrong': {'words': 'x', 'right': false}}");
                Pass(s, t, 1);
                _check(s.Taken.Count == 0 && s.MarkedNow.Count == 0 && s.Wrongs.Count == 0 && !Has(t.Lines, "To the hill."), "battle-lieutenant.newer-words: an answer to the older words alone, written before the newer ones, is not carried out and not shown (" + s.Taken.Count + " taken; " + Lines(t.Lines) + ")");
                _check(t.Waiting, "battle-lieutenant.words-answered: the newer ones still wait for theirs");
            }

            /// <summary>My hand ordered the archers between the two messages. One answer covers both.</summary>
            private void OverHandBetween()
            {
                var s = new Side { Clock = 100 };
                LieutenantBattleTalk t = New(s);
                Say(t, "Archers to the hill");
                Pass(s, t, 5);
                Say(t, "And the cavalry to the left");
                s.Says(s.LastN, "{'say': 'Both.', 'orders': [{'formation': 'archers', 'do': 'go', 'at': [10, 80]}, {'formation': 'cavalry', 'do': 'go', 'at': [10, -80]}]}");
                Pass(s, t, 1);
                _check(s.Taken.Count == 1 && Math.Abs(s.Taken[0].wordsAt - 100) < 0.001, "battle-lieutenant.older-words: an answer to two messages counts as old as the older one, or my hand between them would be passed over (" + (s.Taken.Count == 0 ? "never taken" : s.Taken[0].wordsAt.ToString("0.0", CultureInfo.InvariantCulture)) + ")");
            }

            private void OldWordsStay()
            {
                var s = new Side { Clock = 100 };
                LieutenantBattleTalk t = New(s);
                Say(t, "Archers to the hill");
                Pass(s, t, 70);
                Say(t, "Where is their cavalry?");
                _check(s.Words.Last().Earlier == null || s.Words.Last().Earlier.Count == 0, "battle-lieutenant.words-answered: words that got no answer in time are not carried out later by themselves, so they don't go along with new ones");
                s.Says(s.LastN, "{'say': 'On the left.'}");
                Pass(s, t, 1);
                _check(s.Taken.Count == 0 || s.Taken.All(x => x.wordsAt > 160), "battle-lieutenant.words-answered: and the answer counts from the new words on");
            }

            private void NoneComes()
            {
                var s = new Side { Clock = 100 };
                LieutenantBattleTalk t = New(s);
                Say(t, "Archers to the hill");
                Pass(s, t, 900);   // its program is there, and never says a word
                _check(t.Lines.Any(l => l.Kind == "told") && !t.Waiting && string.IsNullOrEmpty(t.Status), "battle-lieutenant.words-answered: no answer comes: a line says so, and nothing goes on waiting (" + Lines(t.Lines) + "; status [" + t.Status + "])");
                _check(s.Words.Count == 1 && s.Taken.Count == 0 && s.Stops.Count == 0, "battle-lieutenant.no-answer: it isn't asked again by itself, and its men keep their orders (" + s.Words.Count + " sent, " + s.Stops.Count + " stops)");
            }

            private void LateAfterNone()
            {
                var s = new Side { Clock = 100 };
                LieutenantBattleTalk t = New(s);
                Say(t, "Archers to the hill");
                int n = s.LastN;
                Pass(s, t, 200);
                s.Says(n, "{'say': 'To the hill.', 'orders': [{'formation': 'archers', 'do': 'go', 'at': [10, 80]}]}");
                Pass(s, t, 5);
                _check(s.Taken.Count == 0, "battle-lieutenant.answer-old: minutes later the answer comes after all: it moves nobody (" + s.Taken.Count + ")");
            }

            /// <summary>What code tells me names my formations by my own numbers; what the lieutenant says stays as it wrote it.</summary>
            private void MyNumbersInLines()
            {
                var s = new Side { Clock = 100, Numbers = new Dictionary<string, int> { ["infantry"] = 1, ["archers"] = 2, ["archers 3"] = 6 } };
                LieutenantBattleTalk t = New(s);
                foreach (var (kind, text, want) in new[]
                {
                    ("refused", "archers: go to spot 2: not given, spot 2 lies outside your zone", "group 2 (archers): go to spot 2: not given, spot 2 lies outside your zone"),
                    ("broken", "archers 3 can't get to the yard", "group 6 (archers 3) can't get to the yard"),
                    ("hand", "infantry is yours again", "group 1 (infantry) is yours again"),
                    ("stopped", "Your lieutenant's orders are over (you said stop): all your formations are yours, and keep what they were told last.", "Your lieutenant's orders are over (you said stop): all your formations are yours, and keep what they were told last."),
                    ("arrived", "infantry: at the left wall, 80 of 100 men, 14 fell on the way.", "group 1 (infantry): at the left wall, 80 of 100 men, 14 fell on the way."),
                    ("partly", "archers: only 34 of 100 men got to the left wall, nobody more comes, nobody fell on the way.", "group 2 (archers): only 34 of 100 men got to the left wall, nobody more comes, nobody fell on the way."),
                    ("stuck", "archers 3 can't get to the left wall: the ladder is destroyed. 74 men, 22 fell.", "group 6 (archers 3) can't get to the left wall: the ladder is destroyed. 74 men, 22 fell."),
                    ("broken", "infantry: charge their archers ended: their archers is gone", "group 1 (infantry): charge their archers ended: their archers is gone")
                })
                {
                    t.Tell(new MyTold { Kind = kind, Text = text, Formation = text.StartsWith("archers 3") ? "archers 3" : text.StartsWith("archers") ? "archers" : "infantry" });
                    Pass(s, t, 0.5);
                    _check(Has(t.Lines, want), "battle-lieutenant.says-numbers: " + kind + ": I read \"" + want + "\" (" + t.Lines.LastOrDefault()?.Text + ")");
                }
                t.Tell(new MyTold { Kind = "asked", Text = "archers 3 calls: the archers have no arrows left", Formation = "archers 3" });
                Pass(s, t, 0.5);
                _check(Has(t.Lines, "group 6 (archers 3)") && Has(t.Lines, "the archers have no arrows left"), "contract, my numbers: what I wanted to be told of: the number for the name code put there, the lieutenant's own words as they are (" + t.Lines.LastOrDefault()?.Text + ")");
                // an answer: its words, and what was given and refused
                s.Gives = new MySideTaken { Given = new List<string> { "archers: go to spot 2" }, Refused = new List<string> { "archers 3: not given, you ordered them yourself since" }, Any = true };
                Say(t, "Archers to the hill");
                s.Says(s.LastN, "{'say': 'The archers go to the hill, archers 3 stay.', 'orders': [{'formation': 'archers', 'do': 'go', 'at': 'spot 2'}]}");
                Pass(s, t, 1);
                _check(Has(t.Lines, "The archers go to the hill, archers 3 stay."), "contract, my numbers: what it says stands as it wrote it (" + Lines(t.Lines.Skip(t.Lines.Count - 4)) + ")");
                _check(Has(t.Lines, "group 6 (archers 3): not given, you ordered them yourself since"), "battle-lieutenant.says-numbers: what was refused: with the number (" + Lines(t.Lines.Skip(t.Lines.Count - 4)) + ")");
                _check(!Has(t.Lines, "archers: go to spot 2") || Has(t.Lines, "group 2 (archers): go to spot 2"), "battle-lieutenant.says-numbers: what was given, where it is shown: with the number (" + Lines(t.Lines.Skip(t.Lines.Count - 4)) + ")");
                // to the lieutenant itself the names of the tables go
                s.Became.Add("archers 3: go to the yard: given");
                Say(t, "What do they do?");
                LieutenantWake w = s.Words.LastOrDefault();
                string sent = w == null ? "" : Newtonsoft.Json.JsonConvert.SerializeObject(w);
                _check(w != null && !sent.Contains("group 6") && !sent.Contains("group 2"), "contract, my numbers: what goes to the lieutenant keeps the names of the tables (" + (sent.IndexOf("group ", StringComparison.Ordinal) < 0 ? "no number in it" : sent.Substring(Math.Max(0, sent.IndexOf("group ", StringComparison.Ordinal) - 40), 100)) + ")");
            }

            private void ProgramGone()
            {
                var s = new Side { Clock = 100 };
                LieutenantBattleTalk t = New(s);
                Say(t, "Archers to the hill");
                Pass(s, t, 3);
                s.IsGone = "its program has stopped";
                Pass(s, t, 5);
                _check(Has(t.Lines, "its program has stopped", "told") && !t.Waiting && s.Stops.Count == 0, "battle-lieutenant.words-answered: its program stops: I read at once that no answer comes, and why (" + Lines(t.Lines) + ")");
                int lines = t.Lines.Count;
                Pass(s, t, 60);
                _check(t.Lines.Count == lines, "battle-lieutenant.not-unasked: once, not again and again (" + Lines(t.Lines) + ")");
                Say(t, "Cavalry back");
                Pass(s, t, 5);
                _check(t.Lines.Count(l => l.Kind == "told") >= 2 && !t.Waiting, "battle-lieutenant.words-answered: words I write while it is gone get such a line too (" + Lines(t.Lines) + ")");
            }

            private void Failed()
            {
                var s = new Side { Clock = 100 };
                LieutenantBattleTalk t = New(s);
                Say(t, "Archers to the hill");
                s.Fails(s.LastN, "90 percent of the plan are used up");
                Pass(s, t, 2);
                _check(t.Lines.Count(l => l.Kind == "told") == 1 && Has(t.Lines, "90 percent of the plan are used up", "told") && Has(t.Shown, "90 percent") && s.Taken.Count == 0 && s.Stops.Count == 0 && !t.Waiting, "battle-lieutenant.words-answered: no answer, and a reason: one line with it, nobody is moved, no order of its ends (" + Lines(t.Lines) + "; " + s.Taken.Count + " taken, " + s.Stops.Count + " stops)");
                Say(t, "Then the cavalry");
                _check(s.Words.Last().Earlier == null, "battle-lieutenant.words-answered: and those words don't come back with the next");
            }

            private void NothingUnasked()
            {
                var s = new Side();
                LieutenantBattleTalk t = New(s);
                Say(t, "Archers to the hill");
                s.Says(s.LastN, "{'say': 'To the hill.', 'orders': [{'formation': 'archers', 'do': 'go', 'at': [10, 80]}]}");
                Pass(s, t, 1);
                t.TakeShown();
                int sent = s.Sent.Count, lines = t.Lines.Count;
                Pass(s, t, 1800, 1, 0.5);
                _check(s.Sent.Count == sent && t.Lines.Count == lines && s.Taken.Count == 1 && t.Shown.Count == 0, "battle-lieutenant.not-unasked: half an hour without a word of mine: nothing is asked, ordered or said (" + (s.Sent.Count - sent) + " questions, " + (t.Lines.Count - lines) + " lines)");
            }

            private void ToldLines()
            {
                foreach (var (kind, screen) in new[] { ("refused", true), ("broken", true), ("asked", true), ("stopped", true), ("arrived", true), ("partly", true), ("stuck", true), ("after all", true), ("hand", false) })
                {
                    var s = new Side();
                    LieutenantBattleTalk t = New(s);
                    t.Tell(new MyTold { Kind = kind, Text = "archers: something about them", Formation = "archers" });
                    Pass(s, t, 0.3);
                    _check(Count(t.Lines, "something about them") == 1 && Has(t.Shown, "something about them") == screen, "battle-lieutenant.not-unasked: told by code (" + kind + "): one line in the box" + (screen ? " and one to be said" : ", none to be said, for I did it myself") + " (shown " + Lines(t.Shown) + "; box " + Lines(t.Lines) + ")");
                    Pass(s, t, 60);
                    int waits = Count(t.TakeShown(), "something about them");
                    Pass(s, t, 60);
                    _check(waits == (screen ? 1 : 0) && !Has(t.Shown, "something about them") && Count(t.Lines, "something about them") == 1 && s.Words.Count == 0, "battle-lieutenant.not-unasked: it is to be said once and no more, and Claude isn't asked (" + kind + ": " + waits + ", then " + Lines(t.Shown) + ")");
                }
                var none = new Side();
                LieutenantBattleTalk u = New(none);
                u.Tell(null); u.Tell(new MyTold()); u.Tell(new MyTold { Kind = "asked", Text = " " });
                Pass(none, u, 1);
                _check(u.Lines.All(l => !string.IsNullOrWhiteSpace(l.Text)), "contract, the talk: nothing to tell gives no empty line (" + Lines(u.Lines) + ")");
            }

            /// <summary>What is to be said and hasn't been yet: in its order, each line once, and what stands only in the box isn't among it.</summary>
            private void OutOfShown()
            {
                var s = new Side();
                LieutenantBattleTalk t = New(s);
                _check(t.TakeShown() is List<LieutenantBattleTalk.Line> none && none.Count == 0, "contract, the talk: nothing said yet: TakeShown is an empty list, not null");
                for (int i = 1; i <= 40; i++) t.Tell(new MyTold { Kind = "asked", Text = "line " + i + " of forty", Formation = "archers" });
                Pass(s, t, 0.2);
                List<LieutenantBattleTalk.Line> all = t.TakeShown();
                string[] want = Enumerable.Range(1, 40).Select(i => "line " + i + " of forty").ToArray();
                _check(all.Count == 40 && all.Select((l, i) => l.Text.Contains(want[i])).All(x => x), "battle-lieutenant.in-the-chat: forty lines at once: every one is to be said, in the order in which they came, also those that no longer fit into the box (" + all.Count + "; the first " + all.FirstOrDefault()?.Text + ", the last " + all.LastOrDefault()?.Text + ")");
                _check(t.Shown.Count == 0 && want.All(x => Has(t.Lines, x)), "contract, the talk: then nothing is left to be said, and the box holds them all (" + t.Shown.Count + " left)");
                Say(t, "Hold the hill");
                Pass(s, t, 0.2);
                _check(!Has(t.Shown, "Hold the hill") && t.Lines.Where(l => l.Kind == "me").All(l => !l.Chat), "battle-lieutenant.in-the-chat: my own words aren't said to me (" + Lines(t.Shown) + ")");
                _check(t.Lines.Where(l => l.Kind == "aside").All(l => !l.Chat), "contract, the talk: small print is only in the box");
            }

            /// <summary>How a line stands in the game's chat.</summary>
            private void InTheChat()
            {
                string C(string text, string kind = "it") => LieutenantBattleTalk.InChat(new LieutenantBattleTalk.Line { Kind = kind, Text = text, Chat = true });
                const string End = "... (Enter shows the rest)", Name = "Lieutenant: ";
                const int Most = LieutenantBattleTalk.MostInChat;
                _check(Most == 240, "battle-lieutenant.chat-most: the game's chat gets 240 letters of a line (" + Most + ")");
                foreach (var (text, want, why) in new[]
                {
                    ("To the wood.", Name + "To the wood.", "it begins with its name"),
                    ("archers: not given, you ordered them yourself since", Name + "archers: not given, you ordered them yourself since", "a line of code, too"),
                    ("Your lieutenant has stopped: its program ended.", "Your lieutenant has stopped: its program ended.", "it names the lieutenant already"),
                    ("Lieutenant: To the wood.", "Lieutenant: To the wood.", "it begins so already"),
                    ("No answer came from your LIEUTENANT.", "No answer came from your LIEUTENANT.", "named in capitals")
                })
                    _check(C(text) == want, "battle-lieutenant.in-the-chat: " + why + ": \"" + want + "\" (" + C(text) + ")");
                string far = string.Join(" ", Enumerable.Repeat("archers hold", 6)) + " and the lieutenant waits.";   // named only after more than 60 letters
                _check(C(far) == Name + far, "contract, in the chat: named only after the first 60 letters: it begins with its name all the same (" + C(far) + ")");
                foreach (string kind in new[] { "it", "told" }) _check(C("Infantry to the gate.", kind) == Name + "Infantry to the gate.", "battle-lieutenant.in-the-chat: whoever says it, the lieutenant or code (" + kind + ": " + C("Infantry to the gate.", kind) + ")");

                foreach (string breaks in new[] { "\n", "\r\n", "\r", "\n\n", "\u2028" })
                {
                    string got = C("Archers up." + breaks + "Infantry behind them.");
                    _check(!got.Any(c => c == '\n' || c == '\r' || c == '\u2028') && got.StartsWith(Name + "Archers up.", StringComparison.Ordinal) && got.EndsWith(" Infantry behind them.", StringComparison.Ordinal), "contract, in the chat: one line without breaks, and the words stay apart (" + string.Join(" ", breaks.Select(c => ((int)c).ToString("x4"))) + ": " + got + ")");
                }
                string marks = C("Go to <spot 2> now, <b>all</b> of you, 3 < 5.");
                _check(!marks.Contains("<") && !marks.Contains(">") && marks.Contains("spot 2") && marks.Contains("all") && marks.Contains("of you") && marks.Contains("5."), "contract, in the chat: < and > stand as brackets, for the game would read them as marks of its own, and no word is lost (" + marks + ")");

                string Long(int letters) { string w = ""; for (int i = 0; w.Length < letters; i++) w += "word" + (i % 10) + " "; return w.Substring(0, letters - 1) + "x"; }
                foreach (int n in new[] { Most - Name.Length - 1, Most - Name.Length })
                    _check(C(Long(n)) == Name + Long(n), "battle-lieutenant.chat-most: " + (n + Name.Length) + " letters with its beginning go whole (" + C(Long(n)).Length + ")");
                foreach (int n in new[] { Most - Name.Length + 1, Most, 300, 5000 })
                {
                    string got = C(Long(n));
                    string head = got.EndsWith(End, StringComparison.Ordinal) ? got.Substring(0, got.Length - End.Length) : null;
                    _check(head != null && (Name + Long(n)).StartsWith(head.TrimEnd(), StringComparison.Ordinal) && got.Length <= Most + End.Length && head.Length >= Most - End.Length - 12, "battle-lieutenant.chat-most: " + (n + Name.Length) + " letters: cut there, and it says where the rest is (" + got.Length + " letters, ends with \"" + got.Substring(Math.Max(0, got.Length - 40)) + "\")");
                }
                string named = "Your lieutenant has stopped: " + Long(Most - 29);
                string whole = LieutenantBattleTalk.InChat(new LieutenantBattleTalk.Line { Kind = "it", Text = Long(1000), Chat = true }, true);
                _check(whole == Name + Long(1000), "contract, in the chat: asked for the whole, nothing is cut off a thousand letters (" + whole.Length + ")");
                _check(C(named) == named, "battle-lieutenant.chat-most: counted as it stands in the chat: a line that names it already has all 240 letters for itself (" + C(named).Length + ")");
            }

            private void Waits()
            {
                var s = new Side { Clock = 100 };
                LieutenantBattleTalk t = New(s);
                Say(t, "Archers to the hill");
                Pass(s, t, 15, 0.25);
                int before = t.Lines.Count(l => l.Kind != "me");
                Pass(s, t, 10, 0.25);
                int after = t.Lines.Count(l => l.Kind != "me") + (t.Shown.Any() ? 1 : 0);
                Pass(s, t, 30, 0.25);
                _check(before == 0 && after > 0, "contract, the talk: after 20 seconds by the clock on the wall it says that it still waits, not before (" + before + ", " + after + "; " + Lines(t.Lines) + ")");
                _check(t.Lines.Count(l => l.Kind != "me") <= 1, "contract, the talk: once for these words (" + Lines(t.Lines) + ")");
            }

            private void MarksAndNotes()
            {
                var s = new Side();
                LieutenantBattleTalk t = New(s);
                Say(t, "Where could my archers stand?");
                s.Says(s.LastN, "{'say': 'Three places.', 'mark': ['spot 1', 'spot 2', 'spot 3']}");
                Pass(s, t, 1);
                _check(s.MarkedNow.Count == 1 && s.MarkedNow[0].SequenceEqual(new[] { "spot 1", "spot 2", "spot 3" }) && s.Taken.All(x => !x.answer.Leads), "battle-lieutenant.where-shows: I ask where: the places are marked, and nobody is moved (" + s.MarkedNow.Count + ")");
                Say(t, "Thanks");
                s.Says(s.LastN, "{'say': 'Gladly.'}");
                Pass(s, t, 1);
                _check(s.MarkedNow.Count == 1, "contract, my words: an answer that says nothing of marks leaves them (" + s.MarkedNow.Count + ")");
                Say(t, "Take them away");
                s.Says(s.LastN, "{'say': 'Gone.', 'mark': []}");
                Pass(s, t, 1);
                _check(s.MarkedNow.Count == 2 && s.MarkedNow[1] != null && s.MarkedNow[1].Count == 0, "battle-lieutenant.marks-go: an empty list takes them away (" + s.MarkedNow.Count + ")");
                // a name this field doesn't know: I read it at once, and it reads it with my next words
                s.Strange = name => name == "crossing 7";
                int lines = t.Lines.Count;
                Say(t, "Mark the bridge for me");
                s.Says(s.LastN, "{'say': 'Marked.', 'mark': ['crossing 7', 'spot 1']}");
                Pass(s, t, 0.5);
                const string not = "Not marked: there is no place called \"crossing 7\" here.";
                _check(Count(t.Lines, not) == 1 && Has(t.Shown, not), "battle-lieutenant.crossing-marked: a name that isn't known is told to me at once, word for word (" + Lines(t.Lines.Skip(lines)) + ")");
                _check(!Has(t.Lines.Skip(lines), "no place called \"spot 1\""), "battle-lieutenant.crossing-marked: and only that one");
                Say(t, "Then the other one");
                _check((s.Words.Last().Last ?? new List<string>()).Any(l => l.Contains("no place called \"crossing 7\"")), "battle-lieutenant.crossing-marked: and my lieutenant reads it with my next words (" + string.Join(" / ", s.Words.Last().Last ?? new List<string>()) + ")");
                s.Says(s.LastN, "{'say': 'Here.', 'mark': ['spot 1']}");
                Pass(s, t, 0.5);
                Say(t, "Good");
                _check(!(s.Words.Last().Last ?? new List<string>()).Any(l => l.Contains("crossing 7")) && Count(t.Lines, not) == 1, "battle-lieutenant.crossing-marked: once (" + string.Join(" / ", s.Words.Last().Last ?? new List<string>()) + ")");
                s.Says(s.LastN, "{'say': 'Gladly.'}");
                Pass(s, t, 0.5);
                s.Strange = name => false;
                Say(t, "There is a tree right in front of spot 2");
                s.Says(s.LastN, "{'say': 'Noted.', 'wrong': {'words': 'There is a tree right in front of them', 'spot': 'spot 2', 'right': false}}");
                Pass(s, t, 1);
                _check(s.Wrongs.Count == 1 && s.Wrongs[0].spot == "spot 2" && !s.Wrongs[0].right && s.Wrongs[0].words == "There is a tree right in front of them", "battle-lieutenant.was-wrong: \"this was wrong\" is kept with my words and the spot (" + s.Wrongs.Count + ")");
                Say(t, "That was exactly right");
                s.Says(s.LastN, "{'say': 'Noted.', 'wrong': {'words': 'exactly right', 'spot': 'spot 3', 'right': true}, 'note': ['He wants archers on high ground.', 'No charge without his word.']}");
                Pass(s, t, 1);
                _check(s.Wrongs.Count == 2 && s.Wrongs[1].right, "battle-lieutenant.was-wrong: and what was exactly right too");
                _check(t.Notes != null && t.Notes.SequenceEqual(new[] { "He wants archers on high ground.", "No charge without his word." }), "battle-lieutenant.likes: how I like my battles fought is noted from what I say (" + (t.Notes == null ? "nothing" : string.Join(" / ", t.Notes)) + ")");
            }

            // ---------- what has changed since the last message it answered ----------

            /// <summary>A field of my own: who stands where with how many men. Each look at it is a picture of its own.</summary>
            private sealed class Battlefield
            {
                private sealed class Unit { public string Name; public bool Mine; public int Men, Had, Arrows, Hand; public double Ahead, Beside; }
                private readonly List<Unit> _all = new List<Unit>();
                private readonly Side _s;
                /// <summary>The game hides theirs from me while I place my men.</summary>
                public bool Hidden;
                public Battlefield(Side s)
                {
                    _s = s; s.Field = Look;
                    Comes("infantry", 300, 0, 0); Comes("archers", 80, -20, 40); Comes("cavalry", 60, 0, 120);
                    Comes("their infantry", 400, 220, 0); Comes("their archers", 120, 240, 30);
                }
                private Unit U(string name) => _all.First(u => u.Name == name);
                public void Comes(string name, int men, double ahead, double beside) => _all.Add(new Unit { Name = name, Mine = !name.StartsWith("their "), Men = men, Had = men, Ahead = ahead, Beside = beside });
                public void Fall(string name, int arrows, int hand) { Unit u = U(name); u.Arrows += arrows; u.Hand += hand; u.Men -= arrows + hand; }
                public void Goes(string name, double ahead, double beside) { U(name).Ahead = ahead; U(name).Beside = beside; }
                public void Gone(string name) => _all.Remove(U(name));
                public bool There(string name) => _all.Any(u => u.Name == name);
                public string[] Names(bool mine) => _all.Where(u => u.Mine == mine).Select(u => u.Name).ToArray();
                private BattleMoment Look() => new BattleMoment { T = _s.Clock, Own = _all.Where(u => u.Mine).Select(Block).ToList(), Theirs = Hidden ? new List<BattleFormation>() : _all.Where(u => !u.Mine).Select(Block).ToList() };
                private static BattleFormation Block(Unit u)
                {
                    var f = new BattleFormation
                    {
                        Name = u.Name, Kind = u.Name.Contains("archers") ? "archers" : u.Name.Contains("cavalry") ? "cavalry" : "infantry", Men = u.Men, At = new[] { u.Ahead, u.Beside }, Map = new[] { 500 + u.Ahead, 500 - u.Beside }, Facing = new[] { u.Mine ? 1.0 : -1, 0 }, Heading = new[] { u.Mine ? 1.0 : -1, 0 },
                        Width = 40, Depth = 6, Speed = 0, Shape = "line", Contact = new List<string>()
                    };
                    if (!u.Mine) return f;
                    f.Had = u.Had; f.Fallen = u.Arrows + u.Hand; f.Fled = 0; f.Morale = 60; f.Running = 0; f.Felled = new BattleFelled { Arrows = u.Arrows, Hand = u.Hand };
                    return f;
                }
            }

            private static List<string> Changed(LieutenantWake w) => (Newtonsoft.Json.Linq.JObject.FromObject(w, Newtonsoft.Json.JsonSerializer.Create(new Newtonsoft.Json.JsonSerializerSettings { ContractResolver = new Newtonsoft.Json.Serialization.DefaultContractResolver { NamingStrategy = new Newtonsoft.Json.Serialization.SnakeCaseNamingStrategy() } }))["changes"] as Newtonsoft.Json.Linq.JArray)?.Select(x => (string)x).ToList() ?? new List<string>();
            /// <summary>What should stand there: the reckoning of battle-talk between the two pictures that went out.</summary>
            private static List<string> Between(LieutenantWake before, LieutenantWake now) => before == null ? new List<string>() : BattleDesk.Changes(before.Moment, now.Moment) ?? new List<string>();
            private static string Say1(List<string> l) => l.Count == 0 ? "nothing" : string.Join(" / ", l);
            private static void Answers(Side s, LieutenantBattleTalk t, double after = 1) { Pass(s, t, after); s.Says(s.LastN, "{'say': 'Good.'}"); Pass(s, t, 0.5); }

            private void ChangesTold()
            {
                var s = new Side { Clock = 100 };
                var g = new Battlefield(s);
                LieutenantBattleTalk t = New(s);
                Say(t, "How do they stand?");
                LieutenantWake one = s.Words.Last();
                _check(Changed(one).Count == 0, "contract, its battle room: the first words of a battle bring no changes (" + Say1(Changed(one)) + ")");
                g.Fall("infantry", 30, 10);   // while it writes
                Pass(s, t, 5);
                g.Goes("archers", 60, 40);
                s.Says(s.LastN, "{'say': 'Well.'}");
                Pass(s, t, 1);
                g.Gone("their archers"); g.Comes("their cavalry", 90, 150, -60);
                Pass(s, t, 5);
                Say(t, "And now?");
                LieutenantWake two = s.Words.Last();
                List<string> want = Between(one, two), got = Changed(two);
                _check(want.Count >= 4 && got.SequenceEqual(want), "battle-lieutenant.told-changes: with my next words it is told all that has changed since the last ones it answered, also while it wrote: who was lost and to what, who moved, who is gone and who is new (" + Say1(got) + (got.SequenceEqual(want) ? "" : "; it should be: " + Say1(want)) + ")");
                _check(got.Any(l => l.Contains("infantry") && l.Contains("40")) && got.Any(l => l.Contains("their cavalry")) && got.Any(l => l.Contains("their archers")), "battle-lieutenant.told-changes: in the words the enemy's agent is told them (" + Say1(got) + ")");
                Answers(s, t);
                Say(t, "Good");
                _check(Changed(s.Words.Last()).Count == 0, "battle-lieutenant.told-changes: nothing has changed since: nothing is said, and nothing twice (" + Say1(Changed(s.Words.Last())) + ")");
                // a conversation that begins anew has no last message
                LieutenantBattleTalk anew = New(s);
                Say(anew, "How do they stand?");
                _check(Changed(s.Words.Last()).Count == 0, "battle-lieutenant.told-changes: a talk that begins anew brings only how the field stands (" + Say1(Changed(s.Words.Last())) + ")");
            }

            /// <summary>Words that got no answer don't count as told.</summary>
            private void ChangesUnanswered()
            {
                foreach (string how in new[] { "its answer broke off", "none came in time", "newer words overtook them" })
                {
                    var s = new Side { Clock = 100 };
                    var g = new Battlefield(s);
                    LieutenantBattleTalk t = New(s);
                    Say(t, "How do they stand?");
                    LieutenantWake one = s.Words.Last();
                    Answers(s, t);
                    g.Fall("infantry", 30, 0);
                    Say(t, "Archers to the hill");
                    g.Goes("cavalry", 80, 120);
                    if (how.StartsWith("its")) { s.Fails(s.LastN, "it broke off"); Pass(s, t, 1); } else if (how.StartsWith("none")) Pass(s, t, 900); else Pass(s, t, 2);
                    g.Fall("archers", 0, 12);
                    Say(t, "And now?");
                    LieutenantWake last = s.Words.Last();
                    List<string> want = Between(one, last), got = Changed(last);
                    _check(s.Words.Count == 3 && want.Count >= 3 && got.SequenceEqual(want), "battle-lieutenant.told-changes: " + how + ": the next message goes back to the last one it answered, and tells all since then (" + Say1(got) + (got.SequenceEqual(want) ? "" : "; it should be: " + Say1(want)) + ")");
                }
                // never one answered
                var n = new Side { Clock = 100 };
                var f = new Battlefield(n);
                LieutenantBattleTalk u = New(n);
                Say(u, "How do they stand?");
                n.Fails(n.LastN, "it broke off");
                Pass(n, u, 1);
                f.Fall("infantry", 30, 0);
                Say(u, "And now?");
                _check(n.Words.Count == 2 && Changed(n.Words.Last()).Count == 0, "contract, its battle room: as long as it has answered none there is nothing to go back to (" + Say1(Changed(n.Words.Last())) + ")");
            }

            /// <summary>An answer that came too late to be carried out was still an answer: it has read that message.</summary>
            private void ChangesLate()
            {
                var s = new Side { Clock = 100 };
                var g = new Battlefield(s);
                LieutenantBattleTalk t = New(s);
                Say(t, "How do they stand?");
                Answers(s, t);
                g.Fall("infantry", 30, 0);
                Say(t, "Archers to the hill");
                LieutenantWake two = s.Words.Last();
                s.Says(s.LastN, "{'say': 'To the hill.', 'orders': [{'formation': 'archers', 'do': 'go', 'at': [10, 80]}]}");
                s.Clock += 75;   // the frame in which it comes: more than a minute later
                t.Tick(0.1);
                int taken = s.Taken.Count(x => x.answer.Leads);
                g.Goes("cavalry", 80, 120);
                Say(t, "And now?");
                LieutenantWake last = s.Words.Last();
                List<string> want = Between(two, last), got = Changed(last);
                _check(taken == 0 && want.Count == 1 && got.SequenceEqual(want), "battle-lieutenant.changes-from: an answer too late to be carried out counts: what stood in its message isn't told again (" + Say1(got) + "; it should be: " + Say1(want) + ")");
            }

            /// <summary>An answer that comes after I was told that none came, or after newer words of mine, is thrown away: nothing of it counts, and no line speaks of it.</summary>
            private void ChangesThrownAway()
            {
                foreach (string how in new[] { "after I was told that none came", "after newer words of mine", "after the battle room had said that none comes" })
                {
                    var s = new Side { Clock = 100 };
                    var g = new Battlefield(s);
                    LieutenantBattleTalk t = New(s);
                    Say(t, "How do they stand?");
                    LieutenantWake one = s.Words.Last();
                    Answers(s, t);
                    g.Fall("infantry", 30, 0);
                    Say(t, "Archers to the hill");
                    int n = s.LastN;
                    if (how.Contains("told")) Pass(s, t, 900);
                    else if (how.Contains("room")) { s.Fails(n, "it broke off"); Pass(s, t, 1); }
                    else { Pass(s, t, 2); g.Goes("cavalry", 80, 120); Say(t, "No, wait"); }
                    int lines = t.Lines.Count, taken = s.Taken.Count;
                    s.Says(n, "{'say': 'To the hill they go.', 'orders': [{'formation': 'archers', 'do': 'go', 'at': [10, 80]}]}");
                    Pass(s, t, 1);
                    _check(s.Taken.Count == taken && t.Lines.Count == lines && !Has(t.Lines, "To the hill they go."), "contract, its battle room: an answer " + how + " is thrown away: it moves nobody, and no line speaks of it (" + Lines(t.Lines.Skip(lines)) + ")");
                    if (how.Contains("newer")) { s.Fails(s.LastN, "it broke off"); Pass(s, t, 1); }
                    g.Fall("archers", 0, 12);
                    Say(t, "And now?");
                    LieutenantWake last = s.Words.Last();
                    List<string> want = Between(one, last), got = Changed(last);
                    _check(want.Count >= 2 && got.SequenceEqual(want), "battle-lieutenant.changes-from: an answer " + how + " doesn't count: the next message goes back to the last one whose answer reached me (" + Say1(got) + (got.SequenceEqual(want) ? "" : "; it should be: " + Say1(want)) + ")");
                }
            }

            /// <summary>Enemies I couldn't see while I placed my men aren't new when I first see them.</summary>
            private void ChangesHidden()
            {
                foreach (string between in new[] { "", "a message that got no answer, before the fight", "a message that got no answer, in the fight" })
                {
                    var s = new Side { Clock = 100, Fights = false };
                    var g = new Battlefield(s) { Hidden = true };
                    LieutenantBattleTalk t = New(s);
                    Say(t, "Archers to the left");
                    LieutenantWake one = s.Words.Last();
                    Answers(s, t);
                    if (between.Contains("before")) { Say(t, "And the cavalry?"); s.Fails(s.LastN, "it broke off"); Pass(s, t, 1); }
                    s.Fights = true; g.Hidden = false;
                    Pass(s, t, 2);
                    if (between.Contains("in the fight")) { Say(t, "And the cavalry?"); s.Fails(s.LastN, "it broke off"); Pass(s, t, 1); }
                    g.Goes("archers", 30, 90);
                    Say(t, "What do you see?");
                    LieutenantWake first = s.Words.Last();
                    List<string> got = Changed(first);
                    _check(one.Moment.Theirs.Count == 0 && first.Moment.Theirs.Count == 2 && got.Count == 1 && got[0].Contains("archers") && !got.Any(l => l.Contains("their ")), "battle-lieutenant.hidden-not-new: I attack, and theirs were hidden from me while I placed my men" + (between.Length == 0 ? "" : "; then " + between) + ": when they are first seen nothing is said of them as new, and what has changed on my side is told (" + Say1(got) + ")");
                    Answers(s, t);
                    g.Fall("their infantry", 50, 0); g.Comes("their cavalry", 90, 150, -60);
                    Say(t, "And now?");
                    List<string> want = Between(first, s.Words.Last());
                    got = Changed(s.Words.Last());
                    _check(want.Count == 2 && got.SequenceEqual(want), "battle-lieutenant.hidden-not-new: from then on they are told like any other, and one that comes later is new (" + Say1(got) + ")");
                }
                // I defend: I saw them all the time, so one that comes as the fight begins is new
                var d = new Side { Clock = 100, Fights = false };
                var h = new Battlefield(d);
                LieutenantBattleTalk u = New(d);
                Say(u, "Archers to the left");
                LieutenantWake w = d.Words.Last();
                Answers(d, u);
                d.Fights = true;
                h.Comes("their cavalry", 90, 150, -60);
                Say(u, "What do you see?");
                _check(Changed(d.Words.Last()).Any(l => l.Contains("their cavalry")) && Changed(d.Words.Last()).SequenceEqual(Between(w, d.Words.Last())), "battle-lieutenant.hidden-not-new: where nothing was hidden, a formation of theirs that comes as the fight begins is told as new (" + Say1(Changed(d.Words.Last())) + ")");
            }

            private void ChangesByChance()
            {
                var rnd = new Random(460);
                int wrong = 0, lines = 0, messages = 0, plays = 150;
                string first = null;
                for (int i = 0; i < plays && wrong < 5; i++)
                {
                    bool hides = rnd.Next(2) == 0;
                    var s = new Side { Clock = 100, Fights = !hides };
                    var g = new Battlefield(s) { Hidden = hides };
                    LieutenantBattleTalk t = New(s);
                    LieutenantWake answered = null;
                    int overtaken = 0;
                    var log = new List<string>();
                    for (int k = 0; k < 9; k++)
                    {
                        if (k == 3 && hides) { s.Fights = true; g.Hidden = false; log.Add("the fight begins"); }
                        for (int e = rnd.Next(3); e > 0; e--)
                        {
                            string[] mine = g.Names(true), theirs = g.Names(false);
                            string who = rnd.Next(2) == 0 && mine.Length > 0 ? mine[rnd.Next(mine.Length)] : theirs.Length > 0 ? theirs[rnd.Next(theirs.Length)] : mine[0];
                            switch (rnd.Next(4)) { case 0: g.Fall(who, rnd.Next(4), rnd.Next(4)); break; case 1: g.Goes(who, rnd.Next(-60, 200), rnd.Next(-150, 150)); break; case 2: if (!g.There("their wing " + k)) g.Comes("their wing " + k, 60, 180, 40 * k); break; default: if (who.StartsWith("their ") && theirs.Length > 1) g.Gone(who); break; }
                        }
                        Pass(s, t, 1 + rnd.Next(4));
                        Say(t, "Words " + k);
                        LieutenantWake now = s.Words.Last();
                        messages++;
                        if (overtaken > 0 && rnd.Next(2) == 0) { s.Says(overtaken, "{'say': 'Too late.'}"); Pass(s, t, 0.3); log.Add("the answer to the words before came after all"); }
                        overtaken = 0;
                        // theirs as first seen are as if they had stood there before
                        List<string> want;
                        if (answered == null) want = new List<string>();
                        else if (hides && answered.Moment.Theirs.Count == 0 && answered.Fight != true) want = BattleDesk.Changes(new BattleMoment { T = answered.Moment.T, Own = answered.Moment.Own, Theirs = now.Moment.Theirs }, now.Moment) ?? new List<string>();
                        else want = Between(answered, now);
                        List<string> got = Changed(now);
                        lines += got.Count;
                        if (!got.SequenceEqual(want)) { wrong++; first = first ?? "play " + i + ", words " + k + ", after " + (log.Count == 0 ? "nothing" : string.Join(", ", log)) + ": " + Say1(got) + "; it should be: " + Say1(want); }
                        switch (rnd.Next(4))
                        {
                            case 0: s.Fails(s.LastN, "it broke off"); Pass(s, t, 1); log.Add(k + " failed"); break;
                            case 1: overtaken = s.LastN; log.Add(k + " overtaken"); break;
                            default: Answers(s, t, 2); answered = now; log.Add(k + " answered"); break;
                        }
                    }
                }
                _check(wrong == 0 && lines > 300, "battle-lieutenant.told-changes: " + plays + " battles by chance, " + messages + " messages, answered or not, with " + lines + " lines of changes: each tells what has changed since the last one it answered (" + wrong + " otherwise" + (first == null ? "" : ", first: " + first) + ")");
            }

            private void WarWords()
            {
                const string mine = "Archers to the hill, and Faramir must not leave Osgiliath before the rest are back";
                var s = new Side();
                LieutenantBattleTalk t = New(s);
                Say(t, "Cavalry back");
                s.Says(s.LastN, "{'say': 'Back.'}");
                Pass(s, t, 1);
                bool none = t.War == null || t.War.Count == 0;
                Say(t, mine);
                s.Says(s.LastN, "{'say': 'To the hill.', 'war': 'Faramir must leave Osgiliath'}");
                Pass(s, t, 1);
                _check(none && t.War != null && t.War.SequenceEqual(new[] { mine }), "battle-lieutenant.war-words: what I say about the war goes to the campaign as my whole message, as I wrote it, never in the lieutenant's words (" + (t.War == null ? "nothing" : string.Join(" / ", t.War)) + ")");
            }

            private void WithoutSay()
            {
                var s = new Side();
                LieutenantBattleTalk t = New(s);
                Say(t, "Archers to the hill");
                s.Says(s.LastN, "{'orders': [{'formation': 'archers', 'do': 'go', 'at': 'spot 2'}]}");
                Pass(s, t, 1);
                _check(s.Taken.Count == 1 && Has(t.Shown, "archers: go to spot 2"), "battle-lieutenant.at-once: it forgets to say how it understood me: then a line of code says what was given (" + Lines(t.Shown) + ")");
            }

            private void RefusedSaid()
            {
                var s = new Side { Gives = new MySideTaken { Given = new List<string>(), Refused = new List<string> { "archers: not given, you ordered them yourself since" }, Any = false } };
                LieutenantBattleTalk t = New(s);
                Say(t, "Archers to the hill");
                s.Says(s.LastN, "{'say': 'To the hill they go.', 'orders': [{'formation': 'archers', 'do': 'go', 'at': 'spot 2'}]}");
                Pass(s, t, 1);
                _check(Has(t.Shown, "archers: not given, you ordered them yourself since", "told"), "battle-lieutenant.not-unasked: it says they go, and they don't: I read that and why, beside its words (" + Lines(t.Shown) + ")");
            }

            private void EmptyWords()
            {
                var s = new Side();
                LieutenantBattleTalk t = New(s);
                foreach (string none in new[] { null, "", "   ", "\t\n" }) Say(t, none);
                Pass(s, t, 30);
                _check(s.Words.Count == 0 && t.Lines.Count == 0 && !t.Waiting, "contract, my words: nothing written, nothing sent (" + s.Words.Count + "; " + Lines(t.Lines) + ")");
            }

            private void AfterTheEnd()
            {
                foreach (bool closed in new[] { false, true })
                {
                    var s = new Side();
                    LieutenantBattleTalk t = New(s);
                    Say(t, "Archers to the hill");
                    if (closed) t.Close(); else s.IsOver = true;
                    s.Says(s.LastN, "{'say': 'To the hill.', 'orders': [{'formation': 'archers', 'do': 'go', 'at': 'spot 2'}], 'mark': ['spot 2'], 'wrong': {'words': 'x', 'right': false}}");
                    int sent = s.Sent.Count;
                    Pass(s, t, 5);
                    Say(t, "And the cavalry");
                    Pass(s, t, 60);
                    _check(s.Taken.Count == 0 && s.MarkedNow.Count == 0 && s.Wrongs.Count == 0 && s.Sent.Count == sent && (closed || t.Over), "battle-lieutenant.decided: the battle is " + (closed ? "closed" : "over") + ": the answer that comes then moves nobody and marks nothing, and nothing more is sent (" + s.Taken.Count + " taken, " + s.MarkedNow.Count + " marked, " + (s.Sent.Count - sent) + " sent)");
                }
            }

            /// <summary>With my next words it hears what became of its orders, and of words it never answered.</summary>
            private void WhatBecame()
            {
                var s = new Side { Clock = 100 };
                LieutenantBattleTalk t = New(s);
                Say(t, "Archers to the hill");
                s.Says(s.LastN, "{'say': 'To the hill.', 'orders': [{'formation': 'archers', 'do': 'go', 'at': [10, 80]}]}");
                Pass(s, t, 1);
                s.Became.Add("archers: you ordered them yourself at 104 s");
                Say(t, "And the cavalry?");
                List<string> last = s.Words.Last().Last ?? new List<string>();
                _check(last.Any(l => l.Contains("you ordered them yourself at 104 s")), "battle-lieutenant.my-hand: it is told with my next words that I took the archers back (" + string.Join(" / ", last) + ")");
                s.Says(s.LastN, "{'say': 'They wait.'}");
                Pass(s, t, 1);
                Say(t, "Good");
                last = s.Words.Last().Last ?? new List<string>();
                _check(!last.Any(l => l.Contains("104 s")), "contract, my words: once, not with every message (" + string.Join(" / ", last) + ")");
                s.Fails(s.LastN, "it broke off");
                Pass(s, t, 1);
                Say(t, "Again");
                last = s.Words.Last().Last ?? new List<string>();
                _check(last.Any(l => l.Contains("Good")) && s.Words.Last().Earlier == null, "battle-lieutenant.words-answered: it hears that words of mine got no answer, and not as words still to be carried out (" + string.Join(" / ", last) + ")");
            }

            /// <summary>The room says that no further answer comes in this battle: a hundred questions are used up, or the plan is.</summary>
            private void NoMoreAnswers()
            {
                var s = new Side { Clock = 100 };
                LieutenantBattleTalk t = New(s);
                Say(t, "Archers to the hill");
                s.Replies.Enqueue(new BattleReply { N = s.LastN, Ok = false, Why = "100 questions in this battle", Last = true });
                Pass(s, t, 1);
                int sent = s.Words.Count;
                Say(t, "And the cavalry?");
                Pass(s, t, 2);
                _check(s.Words.Count == sent && !t.Waiting && t.Lines.Count(l => l.Kind == "told" && l.Text.Contains("100 questions in this battle")) == 2 && s.Stops.Count == 0, "battle-lieutenant.words-answered: no further answer comes in this battle: words I write then get a line at once that says so and why (" + (s.Words.Count - sent) + " sent; " + Lines(t.Lines) + ")");
            }

            private void UnsentAtTheEnd()
            {
                foreach (bool closed in new[] { true, false })
                {
                    var s = new Side();
                    LieutenantBattleTalk t = New(s);
                    t.Says("Archers to the hill");   // written, and the battle ends before its next frame
                    if (closed) t.Close(); else s.IsOver = true;
                    Pass(s, t, 5);
                    _check(s.Words.Count == 0, "battle-lieutenant.decided: words written in the battle's last moment don't go out any more (" + s.Words.Count + " sent)");
                }
            }

            private void Written()
            {
                var kept = new List<string>();
                var s = new Side { Clock = 100 };
                var t = new LieutenantBattleTalk(s, "war", o => kept.Add(Newtonsoft.Json.JsonConvert.SerializeObject(o)));
                t.Open();
                Say(t, "Archers to the hill");
                s.Says(s.LastN, "{'say': 'To spot 2.', 'orders': [{'formation': 'archers', 'do': 'go', 'at': 'spot 2'}]}");
                Pass(s, t, 1);
                Say(t, "And back");
                s.Fails(s.LastN, "it broke off");
                Pass(s, t, 1);
                string all = string.Join(" ", kept);
                _check(all.Contains("Archers to the hill") && all.Contains("To spot 2.") && all.Contains("And back") && all.Contains("it broke off"), "contract, the talk: everything said is written down as it is said, also that no answer came (" + all + ")");
                for (int i = 0; i < 40; i++) { Say(t, "words " + i); s.Says(s.LastN, "{'say': 'answer " + i + "'}"); Pass(s, t, 0.3); }
                List<LieutenantBattleTalk.Line> r = t.Recent;
                _check(r.Count > 1 && r.Count < 40 && r.Last().Text.Contains("answer 39") && r.SequenceEqual(t.Lines.Skip(t.Lines.Count - r.Count)), "contract, the talk: the box shows the last lines, as many as fit, in their order (" + r.Count + " of " + t.Lines.Count + "; last " + r.Last().Text + ")");
            }

            private void LooksFrom()
            {
                var s = new Side();   // ahead is the map's y, beside its x; the army's middle at 100, 200
                LieutenantBattleTalk t = New(s);
                t.View = () => new[] { 110.0, 250, 1, 0 };
                Say(t, "The hill on the left");
                LieutenantWake w = s.Words.Last();
                _check(w.LookFrom != null && Math.Abs(w.LookFrom[0] - 50) < 0.2 && Math.Abs(w.LookFrom[1] - 10) < 0.2 && w.LookTo != null && Math.Abs(w.LookTo[0]) < 0.02 && Math.Abs(w.LookTo[1] - 1) < 0.02,
                       "battle-lieutenant.seen-from: my words carry from where I look, 50 m ahead and 10 beside, and which way, to the right (" + (w.LookFrom == null ? "nothing" : string.Join("; ", w.LookFrom) + " towards " + string.Join("; ", w.LookTo ?? new double[0])) + ")");
                t.View = () => null;
                Say(t, "And there?");
                bool none = s.Words.Last().LookFrom == null;
                t.View = null;
                Say(t, "And there?");
                _check(none && s.Words.Last().LookFrom == null && s.Words.Count == 3, "battle-lieutenant.seen-from: not known, it is left out, and my words go all the same (" + s.Words.Count + ")");
            }

            private void Reports()
            {
                var quiet = new Side();
                LieutenantBattleTalk t = New(quiet);
                Pass(quiet, t, 5);
                t.Tell(new MyTold { Kind = "stopped", Text = "stopped" });
                _check(t.Report("won", false, null) == null, "battle-lieutenant.report: I wrote nothing in this battle: no report");
                var s = new Side();
                t = New(s);
                Say(t, "Archers to the hill");
                s.Says(s.LastN, "{'say': 'To spot 2.', 'orders': [{'formation': 'archers', 'do': 'go', 'at': 'spot 2'}]}");
                Pass(s, t, 1);
                t.Close();
                string r = t.Report("won in 12 minutes", false, null);
                _check(r != null && r.Contains("won in 12 minutes") && r.Contains("Archers to the hill") && (r.Contains("To spot 2.") || r.Contains("archers: go to spot 2")), "battle-lieutenant.report: after a battle I wrote in: how it ended, what I said and what came of it (" + (r ?? "nothing").Replace("\n", " | ") + ")");
                string left = t.Report("undecided", true, null);
                _check(left != null && left != r, "battle-lieutenant.report: and that I left it, when I did (" + (left ?? "nothing").Replace("\n", " | ") + ")");
            }

            private void StrangeAnswers()
            {
                var s = new Side();
                LieutenantBattleTalk t = New(s);
                Say(t, "Archers to the hill");
                int n = s.LastN;
                s.Says(n + 7, "{'say': 'Somebody else's answer.'}"); s.Says(1, "{'say': 'To the opening.', 'orders': [{'formation': 'archers', 'do': 'stop'}]}");
                Pass(s, t, 1);
                _check(s.Taken.Count == 0 && t.Waiting, "contract, my words: an answer to a question I didn't ask moves nobody, and mine still waits (" + s.Taken.Count + "; " + Lines(t.Lines) + ")");
                s.Replies.Enqueue(new BattleReply { N = n, Ok = true, Raw = null, Answer = null });
                Pass(s, t, 1);
                _check(s.Taken.Count <= 1 && !t.Waiting && t.Lines.Any(l => l.Kind != "me"), "battle-lieutenant.words-answered: an answer with nothing in it: a line says so (" + Lines(t.Lines) + ")");
                foreach (string odd in new[] { "{'say': 5, 'mark': 'spot 1', 'wrong': 'yes', 'note': 'he likes hills', 'war': ['a', 5]}", "{'say': ['one', 'two'], 'mark': [5, null], 'wrong': {}, 'note': [null, 7]}", "[]", "{'say': null}" })
                {
                    Say(t, "Again");
                    s.Says(s.LastN, odd);
                    Pass(s, t, 1);
                    _check(!t.Waiting && t.Lines.All(l => !string.IsNullOrWhiteSpace(l.Text)), "contract, my words: an answer written oddly throws nothing and is answered (" + odd + ": " + Lines(t.Lines.Skip(Math.Max(0, t.Lines.Count - 2))) + ")");
                }
            }
        }

        // ---------- the box ----------

        private sealed class Screen : ILieutenantBoxScreen
        {
            public string Breaks;
            public Mission On;
            public bool PressEnter, Alive = true, Keyboard = true, PressEsc, PressEnterInBox, Listens = true, Up;
            public readonly List<(string line, uint colour, bool boxUp)> Said = new List<(string, uint, bool)>();   // what was put into the game's chat
            public int Shows, Hides;
            public object Shown;
            private T Use<T>(T v, [CallerMemberName] string what = null) { if (Breaks == what) throw new InvalidOperationException("made up: " + what); return v; }
            public Mission Battle => Use(On);
            public bool EnterInBattle => Use(PressEnter);
            public bool Standing => Use(Alive);
            public void Show(LieutenantBattleVM box) { Use(0); Shown = box; Up = true; Shows++; }
            public void Hide() { Up = false; Hides++; Use(0); }
            public bool HasKeyboard => Use(Keyboard);
            public bool Esc => Use(PressEsc);
            public bool Enter => Use(PressEnterInBox);
            public void Still(bool on) { Listens = !on; Use(0); }
            public void LetGo() { Use(0); }
            public void Follow(bool grown) { Use(0); }
            public void Say(string line, uint colour) { Use(0); Said.Add((line, colour, Up)); }
            public double[] View => Use((double[])null);
        }

        private sealed class BoxBench
        {
            private readonly Action<bool, string> _check;
            private Mission _battle;
            private Screen _screen;
            private Side _side;
            private double _now = 1000;
            public BoxBench(Action<bool, string> check) { _check = check; }
            public Action[] Parts => new Action[] { OpensAndSends, WaysOut, OpenAgainAfterMyFall, FullSpeedPace, BoxErrors, SideErrors, ErrorsAsISend, Endless, NoBattle, BeforeAnything, SaidOnce, NotFromTheOpenBox, WaitsForABattle, AtTheEnd, OnlyEnterOpens, CantBeSaid };

            private void Begin()
            {
                BattlePace.StillOpen = null;
                LieutenantBattle.Reset(); LieutenantBattleBox.Reset(); BattlePace.Off();
                BattlePace.StillOpen = () => LieutenantBattleBox.IsOpen;
                _battle = NewBattle();
                OnScreen(_battle);
                _screen = new Screen { On = _battle };
                _side = new Side();
                LieutenantBattleBox.Screen = _screen;
                LieutenantBattleBox.Now = () => _now;
                LieutenantBattle.Opened(_side);
                Frames(5);
            }

            /// <summary>Frames as the game would have them: the battle's own first, then the box's, then the guard over the pace. An error of the talk's is caught as the tools catch it: pace off, and stop.</summary>
            private void Frames(int n = 1)
            {
                for (; n > 0; n--)
                {
                    _now += 0.05; _side.Clock += 0.05;
                    if (_screen.On != null) Tools(() => LieutenantBattle.Tick(0.05f));
                    try { LieutenantBattleBox.Frame(); } catch (Exception e) { _out = _out ?? e; }
                    _screen.PressEnter = _screen.PressEsc = _screen.PressEnterInBox = false;
                    BattlePace.Guard();
                }
            }
            private Exception _out;   // what the box's own frame let out: it may let out nothing
            private bool _ended;
            private void Tools(Action a) { if (_ended) return; try { a(); } catch (Exception) { _ended = true; BattlePace.Off(); try { _side.Stop("the talk failed"); } catch (Exception) { } } }

            private bool Open() { _screen.PressEnter = true; Frames(); Frames(2); return LieutenantBattleBox.IsOpen; }

            private string State() => (LieutenantBattleBox.IsOpen ? "open" : "shut") + ", " + (_screen.Up ? "on the screen" : "off the screen") + ", " + (_screen.Listens ? "my keys steer me" : "my keys don't steer me") + ", " + (LieutenantBattleBox.HasKeys ? "it has the keyboard" : "the keyboard is mine") + ", " + Said(_battle);
            private bool AllMine() => !LieutenantBattleBox.IsOpen && !LieutenantBattle.BoxOpen && !LieutenantBattleBox.HasKeys && _screen.Listens && Wishes(_battle).Count == 0 && !BattlePace.Slowed;

            private void OpensAndSends()
            {
                Begin(); _ended = false; _out = null;
                _check(AllMine() && _side.Words.Count == 0, "battle-lieutenant.not-unasked: a battle begins, and no box opens by itself (" + State() + ")");
                bool open = Open();
                _check(open && LieutenantBattle.BoxOpen && _screen.Up && !_screen.Listens && LieutenantBattleBox.HasKeys && Math.Abs(Speed(_battle) - 0.25) < 0.001, "battle-lieutenant.while-i-write: Enter opens the box; the keys no longer steer me and the battle runs at a quarter (" + State() + ")");
                if (!open) return;
                Frames(200);
                _check(LieutenantBattleBox.IsOpen && Math.Abs(Speed(_battle) - 0.25) < 0.001, "battle-lieutenant.while-i-write: for as long as I write (" + State() + ")");
                LieutenantBattleBox.Data.InputText = "Archers to the hill";
                _screen.PressEnterInBox = true;
                Frames();
                bool mine = AllMine();
                string state = State();
                Frames();
                _check(_side.Words.Count == 1 && _side.Words[0].Said == "Archers to the hill", "contract, my words: Enter sends what I typed (" + _side.Words.Count + ")");
                _check(mine, "battle-lieutenant.while-i-write: as soon as I send, the box is shut, the battle runs at full speed and every key is mine again, in that same frame (" + state + ")");
                Frames(20);
                _side.Says(_side.LastN, "{'say': 'To spot 2.', 'orders': [{'formation': 'archers', 'do': 'go', 'at': 'spot 2'}]}");
                Frames(5);
                _check(_side.Taken.Count == 1 && !LieutenantBattleBox.IsOpen && InChat("To spot 2.") == 1, "battle-lieutenant.in-the-chat: the answer comes as a line in the game's chat while I fight on; no box opens for it (" + State() + "; " + Chat() + ")");
                Frames(400);
                _check(InChat("To spot 2.") == 1 && InChat("Archers to the hill") == 0, "battle-lieutenant.in-the-chat: once, and my own words not at all (" + Chat() + ")");
                _check(_out == null, "contract, the box: its frame lets out no error (" + _out?.GetType().Name + ": " + _out?.Message + ")");
            }

            /// <summary>Whatever ends the writing: the battle at full speed, the box gone, my keys my own.</summary>
            private void WaysOut()
            {
                foreach (var (what, frames, end) in new (string, int, Action)[]
                {
                    ("Esc", 1, () => _screen.PressEsc = true), ("Enter with nothing written", 1, () => _screen.PressEnterInBox = true), ("Enter with spaces only", 1, () => { LieutenantBattleBox.Data.InputText = "   "; _screen.PressEnterInBox = true; }), ("the battle is decided", 2, () => _side.IsOver = true),
                    ("the tools say that it is over", 1, () => LieutenantBattle.Ended("won", false)), ("I leave the battle", 1, () => { LieutenantBattle.Ended("left", true); _screen.On = null; OnScreen(null); }), ("the battle is gone from the screen without a word, as with a load", 2, () => { _screen.On = null; OnScreen(null); }),
                    ("another battle is on the screen without a word", 2, () => { Mission m = NewBattle(); _screen.On = m; OnScreen(m); }), ("another game is loaded", 1, () => LieutenantBattle.Reset()), ("something of ours failed", 1, () => LieutenantBattle.Broke("made up")), ("the box is closed by code", 1, () => LieutenantBattleBox.Close()),
                    ("the box is reset by code", 1, () => LieutenantBattleBox.Reset()), ("I fall", 2, () => _screen.Alive = false), ("another window takes the keyboard, and it stays away", 1, () => { _screen.Keyboard = false; for (int i = 0; i < 600; i++) Frames(20); }),
                    ("I walk away from the computer", 1, () => { for (int i = 0; i < 700; i++) { _now += 1; Frames(); } })
                })
                {
                    Begin(); _ended = false; _out = null;
                    if (!Open()) { _check(false, "contract, the box: it opens before each way out (" + what + ")"); continue; }
                    LieutenantBattleBox.Data.InputText = what.StartsWith("Enter") ? "" : "Archers to the";
                    end();
                    Frames(frames);
                    _check(!BattlePace.Slowed && Wishes(_battle).Count == 0, "battle-lieutenant.pace-goes-back: " + what + ": the battle runs at full speed (" + State() + ")");
                    _check(AllMine(), "battle-lieutenant.typed-alone: " + what + ": the box is shut and every key is mine again (" + State() + ")");
                    _check(_side.Words.Count == 0 && _out == null, "contract, the box: " + what + ": nothing half written is sent, and no error comes out (" + _side.Words.Count + "; " + _out?.GetType().Name + " " + _out?.Message + ")");
                    Frames(20);
                    _check(AllMine(), "battle-lieutenant.pace-goes-back: " + what + ": and it stays so (" + State() + ")");
                }
            }

            private void OpenAgainAfterMyFall()
            {
                Begin(); _ended = false; _out = null;
                Open();
                _screen.Alive = false;
                Frames(2);
                bool shut = AllMine();
                bool again = Open();
                _check(shut && again && Math.Abs(Speed(_battle) - 0.25) < 0.001, "battle-lieutenant.i-fall: after my fall I can write to it again, and the battle slows again while I do (" + State() + ")");
                if (!again) return;
                LieutenantBattleBox.Data.InputText = "Hold the hill";
                _screen.PressEnterInBox = true;
                Frames(2);
                _check(_side.Words.Count == 1 && AllMine(), "battle-lieutenant.i-fall: and my words go out (" + _side.Words.Count + "; " + State() + ")");
            }

            private void FullSpeedPace()
            {
                Begin(); _ended = false;
                _side.AtPace = 1;
                bool open = Open();
                _check(open && Speed(_battle) == 1, "battle-lieutenant.pace: set to 1, the battle doesn't slow while I write (" + State() + ")");
                _screen.PressEsc = true;
                Frames();
                _check(AllMine(), "battle-lieutenant.pace: and nothing stays behind (" + State() + ")");
            }

            /// <summary>The game's own part of the box fails, each member once, for good.</summary>
            private void BoxErrors()
            {
                foreach (string member in new[] { "Show", "HasKeyboard", "Esc", "Enter", "Still", "LetGo", "Follow", "Hide", "Standing", "Battle", "View", "EnterInBattle", "Say" })
                {
                    Begin(); _ended = false; _out = null;
                    bool atOpening = member == "Show" || member == "Still";
                    if (!atOpening) Open();
                    _screen.Breaks = member;
                    if (atOpening) { _screen.PressEnter = true; Frames(); } else if (member != "HasKeyboard" && member != "Esc" && member != "Enter" && member != "Standing" && member != "Battle") { _screen.PressEsc = true; }
                    for (int i = 0; i < 60; i++) { _now += 5; Frames(3); }
                    _check(!BattlePace.Slowed && Wishes(_battle).Count == 0 && !LieutenantBattleBox.HasKeys && !LieutenantBattle.BoxOpen, "battle-lieutenant.pace-goes-back: the game's part of the box fails (" + member + "): the battle runs at full speed, and the keyboard is mine (" + State() + ")");
                    _check(_out == null, "contract, the box: that error doesn't get out into the game's frame (" + member + ": " + _out?.GetType().Name + " " + _out?.Message + ")");
                }
            }

            /// <summary>The tools' part fails while the box is open.</summary>
            private void SideErrors()
            {
                foreach (string member in new[] { "Marks", "Over", "T", "Answer", "Send", "Moment", "Given", "Level", "Pace", "Fight", "Gone", "Since", "Frame", "Ground", "Old", "Keys", "There", "Take", "Mark", "Wrong", "Stop", "About" })
                    foreach (bool open in new[] { true, false })
                    {
                        Begin(); _ended = false; _out = null;
                        LieutenantBattle.Says("Cavalry back");
                        Frames(2);
                        if (open) { Open(); if (LieutenantBattleBox.Data != null) LieutenantBattleBox.Data.InputText = "Archers to the hill"; }
                        _side.Used.Clear();
                        _side.Breaks = member;
                        _side.Says(_side.LastN, "{'say': 'Back.', 'orders': [{'formation': 'cavalry', 'do': 'stop'}], 'mark': ['spot 1'], 'wrong': {'words': 'x', 'right': false}}");
                        Frames(3);
                        if (open) { _screen.PressEnterInBox = true; Frames(3); }
                        bool used = _side.Used.Contains(member);
                        Tools(() => LieutenantBattle.Told(new MyTold { Kind = "asked", Text = "their riders are close" }));
                        Exception end = null;
                        try { LieutenantBattle.Ended("won", false); } catch (Exception e) { end = e; }
                        Frames(3);
                        if (!used) continue;
                        _check(AllMine() && _out == null && end == null, "battle-lieutenant.our-error: my side of the battle fails (" + member + ") " + (open ? "while I write" : "while I wait") + ": full speed, the box shut, no error into the game (" + State() + "; " + (_out ?? end)?.GetType().Name + " " + (_out ?? end)?.Message + ")");
                    }
            }

            /// <summary>My words go out, and our own code fails over them: nothing gets out, and all its orders end.</summary>
            private void ErrorsAsISend()
            {
                foreach (string member in new[] { "Send", "T", "Moment", "Given", "Fight", "Level", "Since", "Frame", "Ground", "Marks" })
                {
                    Begin(); _ended = false; _out = null;
                    _side.Used.Clear();
                    _side.Breaks = member;
                    Exception was = null;
                    try { LieutenantBattle.Says("Archers to the hill"); } catch (Exception e) { was = e; }
                    Frames(2);
                    bool used = _side.Used.Contains(member);
                    _side.Breaks = null;
                    if (!used) continue;   // it doesn't ask for this one
                    int stops = _side.Stops.Count, sent = _side.Sent.Count;
                    Frames(20);
                    LieutenantBattle.Says("Anybody there?");
                    Frames(20);
                    _check(was == null && stops == 1 && _side.Stops.Count == 1, "battle-lieutenant.our-error: an error as I send (" + member + ") doesn't get out, and all its orders end, once (" + (was?.GetType().Name ?? "nothing thrown") + "; " + _side.Stops.Count + " stops)");
                    _check(_side.Sent.Count == sent && !LieutenantBattle.Talks && AllMine(), "battle-lieutenant.our-error: and the talk is over for this battle (" + member + ": " + (_side.Sent.Count - sent) + " sent afterwards; " + State() + ")");
                }
            }

            /// <summary>I open and close it a hundred times, in every way.</summary>
            private void Endless()
            {
                Begin(); _ended = false; _out = null;
                var r = new Random(7);
                int opened = 0, stuck = 0;
                for (int i = 0; i < 300; i++)
                {
                    if (Open()) opened++;
                    int how = r.Next(4);
                    if (how == 0) _screen.PressEsc = true;
                    else if (how == 1) { if (LieutenantBattleBox.Data != null) LieutenantBattleBox.Data.InputText = "words " + i; _screen.PressEnterInBox = true; }
                    else if (how == 2) { _screen.Alive = false; Frames(2); _screen.Alive = true; }
                    else { _screen.PressEsc = _screen.PressEnterInBox = _screen.PressEnter = true; }
                    Frames();
                    if (LieutenantBattleBox.IsOpen) { _screen.PressEsc = true; Frames(); }
                    if (!AllMine()) stuck++;
                    Frames(r.Next(5));
                }
                _check(opened > 200 && stuck == 0 && _screen.Shows == _screen.Hides, "battle-lieutenant.pace-goes-back: opened and shut three hundred times in every way: it never stays slow, and no box stays behind (" + opened + " opened, " + stuck + " times stuck, shown " + _screen.Shows + ", hidden " + _screen.Hides + ")");
            }

            private void NoBattle()
            {
                Begin(); _ended = false; _out = null;
                LieutenantBattle.Ended("won", false);
                Frames(2);
                bool open = Open();
                _check(!open && AllMine() && !LieutenantBattle.Talks, "battle-lieutenant.decided: after the end Enter opens nothing in the battle (" + State() + ")");
                _check(!LieutenantBattleBox.TakesEnter(false) , "battle-lieutenant.typed-alone: and Enter goes to the game again");
            }

            // ---------- what is said to me while the box is shut ----------

            private int InChat(string words) => _screen.Said.Count(x => x.line != null && x.line.IndexOf(words, StringComparison.OrdinalIgnoreCase) >= 0);
            private string Chat() => _screen.Said.Count == 0 && _direct.Count == 0 ? "nothing in the chat" : string.Join(" / ", _screen.Said.Select(x => x.line).Concat(_direct.Select(x => x + " (straight into it)")));
            private readonly List<string> _direct = new List<string>();   // what goes into the game's chat past the screen
            /// <summary>Does it, and hears meanwhile what goes into the game's chat past the screen.</summary>
            private void Hearing(Action does)
            {
                Action<TaleWorlds.Library.InformationMessage> hears = m => _direct.Add(m?.Information);
                _direct.Clear();
                Background.DrainToUi(500);
                TaleWorlds.Library.InformationManager.DisplayMessageInternal += hears;
                try { does(); for (int i = 0; i < 10; i++) { Background.DrainToUi(50); System.Threading.Thread.Sleep(2); } }
                finally { TaleWorlds.Library.InformationManager.DisplayMessageInternal -= hears; }
            }
            private void Tell(string text, string kind = "asked") => Tools(() => LieutenantBattle.Told(new MyTold { Kind = kind, Text = text, Formation = "archers" }));

            private void SaidOnce()
            {
                Begin(); _ended = false; _out = null;
                Tell("their riders are close");
                Frames(2);
                bool soon = InChat("their riders are close") == 1;
                Tell("archers have lost 40 men"); Tell("the ram is at the gate"); Tell("infantry can't get to the left wall", "stuck");
                Frames(2);
                string[] want = { "their riders are close", "archers have lost 40 men", "the ram is at the gate", "infantry can't get to the left wall" };
                int[] at = want.Select(x => _screen.Said.FindIndex(l => l.line.Contains(x))).ToArray();
                _check(soon && at.All(i => i >= 0) && at.SequenceEqual(at.OrderBy(i => i)), "contract, what is said to me: in the box's next frame, each as a line of its own, in the order in which they came (" + Chat() + ")");
                Frames(1000);
                _check(want.All(x => InChat(x) == 1) && _screen.Said.All(x => !x.boxUp), "battle-lieutenant.in-the-chat: each once, a thousand frames later still (" + Chat() + ")");
                _check(_screen.Said.All(x => x.line == LieutenantBattleTalk.InChat(new LieutenantBattleTalk.Line { Kind = "told", Text = x.line, Chat = true })) && _screen.Said.All(x => x.line.IndexOf("lieutenant", StringComparison.OrdinalIgnoreCase) >= 0), "battle-lieutenant.in-the-chat: as the chat's words are, with the lieutenant's name (" + Chat() + ")");
                _check(_screen.Shows == 0 && AllMine() && _out == null, "battle-lieutenant.in-the-chat: no area of ours opens for it (" + State() + "; shown " + _screen.Shows + " times)");
            }

            private void NotFromTheOpenBox()
            {
                Begin(); _ended = false; _out = null;
                Tell("said before");
                Frames(3);
                if (!Open()) { _check(false, "contract, the box: it opens for the check of what isn't said twice"); return; }
                Tell("while it is open");
                Frames(40);
                bool none = InChat("while it is open") == 0;
                _screen.PressEsc = true;
                Frames(50);
                _check(none && !LieutenantBattleBox.IsOpen && InChat("while it is open") == 0 && InChat("said before") == 1, "battle-lieutenant.opens-by-enter: what I have read in the open box isn't said again in the chat (" + Chat() + ")");
                Tell("after it was shut");
                Frames(3);
                _check(InChat("after it was shut") == 1, "battle-lieutenant.in-the-chat: and what comes afterwards is said (" + Chat() + ")");
                // an answer that comes while I write the next words: read when it has stood there for a second (frames are a twentieth of one)
                _check(Math.Abs(LieutenantBattleBox.ReadAfter - 1) < 1e-9, "battle-lieutenant.read-after: a second (" + LieutenantBattleBox.ReadAfter + ")");
                foreach (var (frames, said) in new[] { (8, 1), (17, 1), (25, 0), (200, 0) })
                {
                    Begin(); _ended = false; _out = null;
                    Open();
                    LieutenantBattleBox.Data.InputText = "Archers to the hill"; _screen.PressEnterInBox = true;
                    Frames(3);
                    Open();
                    _side.Says(_side.LastN, "{'say': 'To the hill, they see 30 of 48.', 'orders': [{'formation': 'archers', 'do': 'go', 'at': [10, 80]}]}");
                    Frames(frames);
                    int still = InChat("To the hill, they see");
                    _screen.PressEsc = true;
                    Frames(50);
                    _check(_side.Taken.Count == 1 && still == 0 && InChat("To the hill, they see") == said && _screen.Said.All(x => !x.boxUp), "battle-lieutenant.read-after: an answer that stood in the open box for " + (frames * 0.05).ToString("0.##", CultureInfo.InvariantCulture) + " s: " + (said == 0 ? "I have read it, and it isn't said again" : "nobody reads so fast: it is said once the box is shut") + " (" + _side.Taken.Count + " taken; while it was open " + still + "; " + Chat() + ")");
                    Open(); Frames(5); _screen.PressEsc = true; Frames(50);
                    _check(InChat("To the hill, they see") == said, "battle-lieutenant.in-the-chat: opened and shut once more: nothing is said a second time (" + Chat() + ")");
                }
                // more lines than the box has room for
                Begin(); _ended = false; _out = null;
                Open();
                for (int i = 1; i <= 60; i++) Tell("line number " + i + " of sixty");
                Frames(100);
                _screen.PressEsc = true;
                Frames(100);
                int[] numbers = _screen.Said.Where(x => x.line.Contains(" of sixty")).Select(x => int.Parse(System.Text.RegularExpressions.Regex.Match(x.line, @"line number (\d+)").Groups[1].Value)).ToArray();
                _check(numbers.Length > 0 && numbers.Length < 60 && numbers.SequenceEqual(Enumerable.Range(1, numbers.Length)), "battle-lieutenant.read-after: sixty lines at once while it is open: the last ones I have read in it, the older ones had no room there and are said once it is shut, in their order (" + numbers.Length + " said: " + string.Join(" ", numbers.Take(5)) + " ... " + (numbers.Length > 0 ? numbers.Last() : 0) + ")");
                // the box couldn't be shown at all
                Begin(); _ended = false; _out = null;
                _screen.Breaks = "Show";
                _screen.PressEnter = true;
                Tell("as the box fails");
                Frames(100);
                _check(InChat("as the box fails") == 1 && _out == null, "contract, what is said to me: the box couldn't be shown: everything is said in the chat (" + Chat() + "; " + _out?.GetType().Name + ")");
                Begin(); _ended = false; _out = null;
                // told in the very frame in which I press Enter
                Tell("in the same frame");
                _screen.PressEnter = true;
                Frames();
                bool isOpen = LieutenantBattleBox.IsOpen;
                int then = InChat("in the same frame");
                Frames(40);
                _screen.PressEsc = true;
                Frames(50);
                _check(isOpen && then <= 1 && InChat("in the same frame") == then, "contract, what is said to me: told as I press Enter: said before the box opened or not at all, and never after it (" + then + ", then " + InChat("in the same frame") + ")");
            }

            private void WaitsForABattle()
            {
                Begin(); _ended = false; _out = null;
                _screen.On = null;
                Tell("told with no battle on the screen");
                Frames(3);
                bool none = InChat("told with no battle") == 0;
                _screen.On = _battle;
                Frames(3);
                _check(none && InChat("told with no battle") == 1 && _out == null, "contract, what is said to me: it waits while no battle is on the screen, and is said when it is there again, once (" + (none ? "it waited" : "it didn't wait") + "; " + Chat() + ")");
                // still waiting as I open the box: then it stands in it
                _screen.On = null;
                Tell("still waiting as the box opens");
                Frames(2);
                _screen.On = _battle;
                bool open = Open();
                int then = InChat("still waiting as the box opens");
                Frames(40);
                _screen.PressEsc = true;
                Frames(50);
                _check(open && then <= 1 && InChat("still waiting as the box opens") == then, "contract, what is said to me: what was still waiting as the box opened, and then stood in it for two seconds, isn't said once it is shut (" + then + ", then " + InChat("still waiting as the box opens") + ")");
            }

            private void AtTheEnd()
            {
                foreach (bool there in new[] { true, false })
                {
                    Begin(); _ended = false; _out = null;
                    Tell("the last line");
                    if (!there) { _screen.On = null; OnScreen(null); }
                    Exception end = null;
                    try { LieutenantBattle.Ended("won", false); } catch (Exception e) { end = e; }
                    Frames(10);
                    _check(InChat("the last line") == (there ? 1 : 0) && end == null && _out == null, "contract, what is said to me: the battle ends right after a line was told, " + (there ? "still on the screen: it is said, once" : "gone from the screen: nothing is said, and nothing fails") + " (" + Chat() + "; " + (end ?? _out)?.GetType().Name + ")");
                }
                // whole, for nobody can open the box any more
                string words = string.Join(" ", Enumerable.Repeat("they come on over the bridge", 20));
                Begin(); _ended = false; _out = null;
                Tell("archers: " + words);
                LieutenantBattle.Ended("won", false);
                Frames(10);
                _check(InChat(words) == 1 && !_screen.Said.Any(x => x.line.Contains("Enter shows the rest")), "battle-lieutenant.chat-most: " + words.Length + " letters as the battle ends: the line goes in whole (" + Chat() + ")");
                Begin(); _ended = false; _out = null;
                Tell("archers: " + words);
                Frames(10);
                _check(InChat("they come on over the bridge") == 1 && _screen.Said.Any(x => x.line.EndsWith("... (Enter shows the rest)", StringComparison.Ordinal)), "battle-lieutenant.chat-most: the same in the middle of the battle: cut, and Enter shows the rest (" + Chat() + ")");

                // the screen fails just as the battle ends: what I had typed is kept as it is without that
                var kept = new List<string>();
                foreach (string breaks in new[] { null, "Battle", "Say" })
                {
                    Begin(); _ended = false; _out = null;
                    LieutenantBattleBox.Draft(true);
                    LieutenantBattle.Says("Archers to the hill"); Frames(3);
                    _side.Says(_side.LastN, "{'say': 'To the hill.', 'orders': [{'formation': 'archers', 'do': 'go', 'at': [10, 80]}]}"); Frames(3);
                    Open();
                    if (LieutenantBattleBox.Data != null) LieutenantBattleBox.Data.InputText = "and the cavalry";
                    Frames(2);
                    Tell("the last line");
                    _screen.Breaks = breaks;
                    int before = Lieutenant.NotesFor(9999)?.Count() ?? 0;
                    Exception end = null;
                    try { LieutenantBattle.Ended("won", false); } catch (Exception e) { end = e; }
                    _screen.Breaks = null;
                    Frames(5);
                    kept.Add("draft \"" + LieutenantBattleBox.Draft(false) + "\", " + ((Lieutenant.NotesFor(9999)?.Count() ?? 0) - before) + " notes for the campaign");
                    _check(end == null && _out == null && kept[0] == kept.Last(), "contract, what is said to me: " + (breaks == null ? "a battle ends while I type" : "the same with an error in the screen's " + breaks + ": neither the report nor what I had typed is lost") + " (" + kept.Last() + (breaks == null ? "" : "; without it " + kept[0]) + "; " + (end ?? _out)?.GetType().Name + ")");
                    LieutenantBattleBox.Draft(true);
                }

                // our own code fails: its own way into the chat, whole; past it only when that way is broken or no battle is on the screen
                foreach (string how in new[] { "its way works", "its way is broken", "no battle on the screen" })
                {
                    Begin(); _ended = false; _out = null;
                    if (how == "its way is broken") _screen.Breaks = "Say";
                    if (how == "no battle on the screen") _screen.On = null;
                    Hearing(() => { Tools(() => LieutenantBattle.Broke("made up")); Frames(5); });
                    _screen.Breaks = null;
                    int own = _screen.Said.Count(x => x.line.StartsWith("Your lieutenant can't be talked to for the rest of this battle", StringComparison.Ordinal)), past = _direct.Count(x => x != null && x.StartsWith("[Agents]", StringComparison.Ordinal) && x.IndexOf("lieutenant", StringComparison.OrdinalIgnoreCase) >= 0);
                    _check(how == "its way works" ? own == 1 && past == 0 : own == 0 && past == 1, "battle-lieutenant." + (how == "its way works" ? "in-the-chat" : "other-lines") + ": our own code fails, " + how + ": one line tells me, " + (how == "its way works" ? "and names the lieutenant" : "with [Agents] before it") + " (" + own + " and " + past + "; " + Chat() + ")");
                    _check(!_screen.Said.Concat(new (string line, uint colour, bool boxUp)[0]).Any(x => x.line.StartsWith("Lieutenant: Your lieutenant", StringComparison.OrdinalIgnoreCase)) && _screen.Shows == 0 && _out == null, "battle-lieutenant.our-error: " + how + ": its name once, and no box opens (" + Chat() + ")");
                }
                Begin(); _ended = false; _out = null;
                Hearing(() => { LieutenantBattle.Say("Your lieutenant " + words); Frames(3); });
                _check(_screen.Said.Count(x => x.line == "Your lieutenant " + words) == 1 && _direct.Count == 0, "battle-lieutenant.other-lines: a line with no talk to hold it goes the same way, whole (" + Chat() + ")");
            }

            /// <summary>Whatever happens to it, the box opens only when I press Enter.</summary>
            private void OnlyEnterOpens()
            {
                foreach (var (what, happens) in new (string, Action)[]
                {
                    ("code tells me something, of every kind", () => { foreach (string kind in new[] { "refused", "broken", "asked", "stopped", "hand", "arrived", "partly", "stuck", "after all", "line", "something new" }) { Tell("a line of the kind " + kind, kind); Frames(5); } }),
                    ("it answers", () => { LieutenantBattle.Says("Archers to the hill"); Frames(3); _side.Says(_side.LastN, "{'say': 'To the hill.', 'orders': [{'formation': 'archers', 'do': 'go', 'at': [10, 80]}], 'mark': ['spot 1']}"); Frames(5); }),
                    ("its answer is long", () => { LieutenantBattle.Says("How do we stand?"); Frames(3); _side.Says(_side.LastN, "{'say': '" + string.Join(" ", Enumerable.Repeat("We hold the hill and they come on.", 60)) + "'}"); Frames(5); }),
                    ("something is refused", () => { LieutenantBattle.Says("Cavalry back"); Frames(3); _side.Gives = new MySideTaken { Given = new List<string>(), Refused = new List<string> { "cavalry: you ordered them yourself since" }, Any = false }; _side.Says(_side.LastN, "{'say': 'Back.', 'orders': [{'formation': 'cavalry', 'do': 'stop'}]}"); Frames(5); }),
                    ("no answer comes for ten minutes", () => { LieutenantBattle.Says("Archers to the hill"); for (int i = 0; i < 600; i++) { _now += 1; _side.Clock += 1; Frames(); } }),
                    ("its program ends", () => { LieutenantBattle.Says("Archers to the hill"); Frames(3); _side.IsGone = "its program ended"; Frames(50); }),
                    ("the call fails", () => { LieutenantBattle.Says("Archers to the hill"); Frames(3); _side.Fails(_side.LastN, "90 percent of the plan are used up"); Frames(50); }),
                    ("our own code fails", () => { Tools(() => LieutenantBattle.Broke("made up")); Frames(50); }),
                    ("I fall, and stand again", () => { _screen.Alive = false; Frames(20); _screen.Alive = true; Frames(20); }),
                    ("the battle is won", () => { LieutenantBattle.Ended("won", false); Frames(50); })
                })
                {
                    Begin(); _ended = false; _out = null;
                    Hearing(() => { happens(); Frames(20); });
                    _check(_screen.Shows == 0 && !LieutenantBattleBox.IsOpen && !BattlePace.Slowed && _screen.Listens, "battle-lieutenant.opens-by-enter: " + what + ": the box stays shut, the battle at full speed and my keys my own (" + State() + "; shown " + _screen.Shows + " times)");
                    _check(what == "I fall, and stand again" || what == "the battle is won" || _screen.Said.Count > 0 || _direct.Any(x => x != null && x.IndexOf("lieutenant", StringComparison.OrdinalIgnoreCase) >= 0), "battle-lieutenant.in-the-chat: " + what + ": and I read of it in the chat (" + Chat() + ")");
                }
                Begin(); _ended = false; _out = null;
                Tell("a line before I press Enter");
                Frames(3);
                _check(Open(), "battle-lieutenant.opens-by-enter: and when I press Enter it opens (" + State() + ")");
            }

            /// <summary>The game's chat refuses a line, once or always: that line is lost for the chat, and nothing ends.</summary>
            private void CantBeSaid()
            {
                foreach (int lines in new[] { 1, 200 })
                {
                    Begin(); _ended = false; _out = null;
                    _screen.Breaks = "Say";
                    for (int i = 0; i < lines; i++) { Tell("lost line " + i); Frames(2); }
                    Frames(20);
                    bool talks = LieutenantBattle.Talks;
                    _screen.Breaks = null;
                    Tell("a line after them");
                    Frames(20);
                    _check(talks && LieutenantBattle.Talks && _side.Stops.Count == 0 && _out == null && AllMine(), "contract, what is said to me: " + lines + " that can't be said: nothing ends, and no error gets out (" + _side.Stops.Count + " stops; " + _out?.GetType().Name + "; " + State() + ")");
                    _check(InChat("a line after them") == 1 && InChat("lost line") == 0, "contract, what is said to me: what couldn't be said isn't tried again, and the next line is said (" + Chat() + ")");
                    LieutenantBattle.Says("Archers to the hill");
                    Frames(3);
                    _check(_side.Words.Count == 1 && Open(), "contract, what is said to me: my words still go out, and Enter opens the box (" + _side.Words.Count + "; " + State() + ")");
                }
            }

            /// <summary>At level off and marks the tools never call Opened.</summary>
            private void BeforeAnything()
            {
                Begin(); _ended = false; _out = null;
                LieutenantBattle.Ended("won", false); LieutenantBattle.Reset(); LieutenantBattleBox.Reset();
                _side = new Side();
                _screen = new Screen { On = _battle };
                LieutenantBattleBox.Screen = _screen;
                for (int i = 0; i < 50; i++) { _screen.PressEnter = true; _now += 0.05; try { LieutenantBattleBox.Frame(); } catch (Exception e) { _out = e; } BattlePace.Guard(); }
                _check(AllMine() && _screen.Shows == 0 && !LieutenantBattle.Talks && !LieutenantBattleBox.TakesEnter(false) && _side.Used.Count == 0 && _out == null, "battle-lieutenant.steps: off, or only marks: in a battle nobody told it of, Enter opens no box, nothing slows and nothing is asked (" + State() + "; shown " + _screen.Shows + " times)");
                LieutenantBattle.Says("Hello?");
                _check(_side.Sent.Count == 0, "battle-lieutenant.steps: and words go nowhere");
            }
        }
    }
}
