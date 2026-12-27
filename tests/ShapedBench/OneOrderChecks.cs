using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using BannerlordAgents.Battle;
using HarmonyLib;
using TaleWorlds.MountAndBlade;

namespace ShapedBench
{
    /// <summary>
    /// When our own code fails at one of my lieutenant's orders, only that order ends (battle-lieutenant.our-error); outside of any order, and at the third failure of a battle, all of them do
    /// (our-error-all). In the made-up battle of OrderChecks, with an error thrown in the middle of the module's own code; the book, the hands and BattleMine's own answer to an error are real.
    /// </summary>
    internal static class OneOrderChecks
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private const string Ours = "a made error";

        /// <summary>Whose order fails, and where: as it is given, or as it is looked after.</summary>
        private static Formation _given, _watched;
        private static void Giving(Formation f) { if (f != null && f == _given) throw new InvalidOperationException(Ours); }
        private static void Watching(Formation f) { if (f != null && f == _watched) throw new InvalidOperationException(Ours); }

        internal static void All()
        {
            var h = new Harmony("one.order.bench");
            h.Patch(typeof(BattleHands).GetMethod("Ways", Any), new HarmonyMethod(typeof(OneOrderChecks).GetMethod(nameof(Giving), Any)));
            h.Patch(typeof(BattleField).GetMethod("Moved", Any), new HarmonyMethod(typeof(OneOrderChecks).GetMethod(nameof(Going), Any)));
            h.Patch(typeof(BattleHands).GetMethod("Apply", Any), new HarmonyMethod(typeof(OneOrderChecks).GetMethod(nameof(Again), Any)));
            h.Patch(typeof(BattleField).GetMethod("Row", Any), new HarmonyMethod(typeof(OneOrderChecks).GetMethod(nameof(Looking), Any)));
            h.Patch(typeof(Formation).GetMethod("OnMassUnitTransferStart", Any), new HarmonyMethod(typeof(OneOrderChecks).GetMethod(nameof(Sending), Any)));
            h.Patch(typeof(BattleField).GetMethod("Moment", Any), new HarmonyMethod(typeof(OneOrderChecks).GetMethod(nameof(Reading), Any)));
            h.Patch(typeof(BattleHands).GetMethod("Turn", Any), new HarmonyMethod(typeof(OneOrderChecks).GetMethod(nameof(Watching), Any)));
            try { AsGiven(); AsLookedAfter(); Guards(); Third(); Unreadable(); Taking(); LookedAt(); CalledBack(); Moved(); Halfway(); NotKnown(); Fallen(); Before(); Said(); }
            finally { h.UnpatchAll("one.order.bench"); _given = _watched = _looked = _sending = _again = null; _field = false; MadeBattle.Over(); }
        }

        /// <summary>My lieutenant's part of that battle, as far as an error of ours goes through it.</summary>
        private sealed class Part
        {
            internal readonly MadeBattle B = new MadeBattle();
            internal readonly BattleMine Mine;
            internal Part()
            {
                Mine = (BattleMine)FormatterServices.GetUninitializedObject(typeof(BattleMine));
                foreach (FieldInfo f in typeof(BattleMine).GetFields(Any).Where(f => !f.IsStatic && !f.IsLiteral && f.GetValue(Mine) == null && f.FieldType.IsClass && f.FieldType.GetConstructor(Type.EmptyTypes) != null && f.FieldType.Assembly != typeof(Mission).Assembly))
                    f.SetValue(Mine, Activator.CreateInstance(f.FieldType));
                MadeBattle.Set(Mine, "_men", B.Book);
                MadeBattle.Set(Mine, "_hands", B.Hands);
                MadeBattle.Set(Mine, "_field", B.Field);
                MadeBattle.Set(Mine, "_level", MyLevel.Orders);
                typeof(MissionBehavior).GetProperty(nameof(MissionBehavior.Mission)).SetValue(Mine, B.Mission);
                B.Hands.Broke = (name, said, what, e) => (bool)typeof(BattleMine).GetMethod("Broke", Any).Invoke(Mine, new object[] { name, said, what, e });
                B.Field.Unreadable = B.Hands.Blame;
            }
            /// <summary>Whatever the game calls goes through BattleMine's Guard.</summary>
            internal void Guard(Action a) => typeof(BattleMine).GetMethod("Guard", Any).Invoke(Mine, new object[] { "a frame of the battle", a });
            internal bool Out => (bool)typeof(BattleMine).GetField("_out", Any).GetValue(Mine);
            internal int Errors => (int)typeof(BattleMine).GetField("_errors", Any).GetValue(Mine);
            internal bool Held(int s) => ((Array)typeof(BattleHands).GetField("_held", Any).GetValue(B.Hands)).GetValue(s) != null;
            internal string State(params int[] places) => string.Join(", ", places.Select(s => B.Name(s) + (Held(s) ? " has its order" : " has none") + (B.Book.Has(B.Name(s)) ? "" : " and is mine")));
            internal bool Has(int s) => Held(s) && B.Book.Has(B.Name(s));
            internal bool Free(int s) => !Held(s) && !B.Book.Has(B.Name(s));
            internal string Go(int s, int x) => "{\"formation\": \"" + B.Name(s) + "\", \"do\": \"go\", \"at\": [" + x + ", " + (s * 20 - 60) + "]}";
            internal List<MyTold> Told() => B.Book.Told();
        }

        private static readonly int[] Three = { 0, 1, 2 };

        private static void AsGiven()
        {
            var p = new Part();
            _given = p.B.Of(1);
            p.Guard(() => p.B.Say(Three.Select(s => p.Go(s, 60)).ToArray()));
            List<MyTold> told = p.Told();
            Check.That("an order that fails as it is given: the other two of the answer stand", p.Has(0) && p.Has(2) && p.Free(1), p.State(Three));
            Check.That("one line says which order it was, and that the fault is ours", told.Count(t => t.Kind == "broken") == 1 && told.Any(t => t.Formation == p.B.Name(1) && t.Text.Contains("our own code failed at \"") && !t.Text.Contains(p.B.Name(1) + ": " + p.B.Name(1))), string.Join(" | ", told.Select(t => t.Text)));
            Check.That("it counts as one failure, and my lieutenant's part goes on", p.Errors == 1 && !p.Out, p.Errors + " counted");
            _given = null;
            p.Guard(() => p.B.Frame(0.5f));
            p.Guard(() => p.B.Say(p.Go(1, 90)));
            Check.That("a new order for that formation works again", p.Has(1), p.State(1));
        }

        private static void AsLookedAfter()
        {
            var p = new Part();
            p.Guard(() => p.B.Say(Three.Select(s => p.Go(s, 60)).ToArray()));
            p.Told();
            _watched = p.B.Of(0);
            p.Guard(() => p.B.Frame(0.5f));
            _watched = null;
            Check.That("an order that fails while it is looked after: only that one ends", p.Free(0) && p.Has(1) && p.Has(2), p.State(Three));
            Check.That("its men keep the march they were told", p.B.Of(0).GetReadonlyMovementOrderReference().OrderEnum == MovementOrder.MovementOrderEnum.Move, p.B.Of(0).GetReadonlyMovementOrderReference().OrderEnum);
            Check.That("I read of it once", p.Told().Count(t => t.Kind == "broken") == 1);
        }

        private static void Guards()
        {
            var p = new Part();
            _given = p.B.Of(MadeBattle.Guards);
            p.Guard(() => p.B.Say(p.Go(0, 60), p.Go(MadeBattle.Guards, 60), p.Go(2, 60)));
            _given = null;
            Check.That("an order for my guards that fails: the others stand", p.Has(0) && p.Has(2) && !p.Held(MadeBattle.Guards), p.State(0, 2, MadeBattle.Guards));
            Check.That("and I am told of it", p.Told().Any(t => t.Kind == "broken" && t.Formation == p.B.Name(MadeBattle.Guards)));
        }

        private static void Third()
        {
            var p = new Part();
            foreach (int s in new[] { 0, 1 }) { _given = p.B.Of(s); p.Guard(() => p.B.Say(p.Go(s, 60), p.Go(3, 60 + s * 10))); }
            Check.That("two failures: my lieutenant still has the formation nothing failed for", p.Has(3) && !p.Out && p.Errors == 2, p.State(3) + ", " + p.Errors + " counted");
            _given = p.B.Of(2);
            p.Guard(() => p.B.Say(p.Go(2, 60), p.Go(4, 60)));
            _given = null;
            Check.That("the third: all orders end, and no more are given in this battle", p.Out && Enumerable.Range(0, 8).All(s => !p.Held(s) && !p.B.Book.Has(p.B.Name(s))), p.State(0, 1, 2, 3, 4) + (p.Out ? "" : ", its part goes on"));
        }

        /// <summary>The field can't be read: no order's fault, so all of them end at once.</summary>
        private static void Unreadable()
        {
            var p = new Part();
            p.Guard(() => p.B.Say(Three.Select(s => p.Go(s, 60)).ToArray()));
            p.Guard(() => p.B.Hands.WatchMine(() => { throw new InvalidOperationException(Ours); }, p.B.Ground, true));
            bool asked = !p.Held(0);
            // a march asks for the field only while it is under way: when nobody asked, an answer does
            if (!asked) p.Guard(() => { MyPart m = p.B.Book.Take(BattleAnswers.Read("{\"orders\": [" + p.Go(4, 60) + "]}", true), p.B.Mission.CurrentTime, p.B.Now()); p.B.Hands.TakeMine(m, () => { throw new InvalidOperationException(Ours); }, p.B.Ground); p.B.Hands.Work(true); });
            Check.That("the field can't be read: that is outside any one order, and all of them end", Three.All(p.Free) && p.Errors == 1, p.State(Three) + ", " + p.Errors + " counted");
        }

        /// <summary>An answer comes in through the talk: an error at it stays in here, and what is refused is said.</summary>
        private static void Taking()
        {
            var p = new Part();
            MadeBattle.Set(p.Mine, "_there", true);
            MadeBattle.Set(p.Mine, "_ground", p.B.Ground);
            BattleAnswer Answer(params string[] orders) => BattleAnswers.Read("{\"orders\": [" + string.Join(", ", orders) + "]}", true);
            MySideTaken t = p.Mine.Take(Answer(p.Go(0, 60), p.Go(1, 60)), p.B.Mission.CurrentTime);
            Check.That("an answer that goes well", t.Refused.Count == 0 && t.Given.Count == 2, string.Join(" | ", t.Refused.Concat(t.Given)));
            _field = true;
            Exception out_ = null;
            try { t = p.Mine.Take(Answer(p.Go(2, 60)), p.B.Mission.CurrentTime); } catch (Exception e) { out_ = e; }
            _field = false;
            Check.That("the field can't be read at an answer: nothing of it gets out into the talk", out_ == null, OrderChecks.Told(out_ ?? new Exception("nothing")));
            Check.That("and all formations are mine again, nothing counts as given", t.Given.Count == 0 && t.Refused.Count == 1 && Enumerable.Range(0, 8).All(s => !p.B.Book.Has(p.B.Name(s))), string.Join(" | ", t.Refused));
            MadeBattle.Set(p.Mine, "_out", true);
            t = p.Mine.Take(Answer(p.Go(3, 60)), p.B.Mission.CurrentTime + 1);
            Check.That("after too many failures an answer is refused in words", t.Given.Count == 0 && t.Refused.Count == 1 && t.Refused[0].Contains("no more orders") && !p.B.Book.Has(p.B.Name(3)), string.Join(" | ", t.Refused));
        }

        private static bool _field;
        private static void Reading() { if (_field) throw new InvalidOperationException(Ours); }

        private static Formation _looked, _sending;
        private static void Looking(Formation f) { if (f == null || f != _looked) return; _looked = null; throw new InvalidOperationException(Ours); }   // once
        private static void Sending(Formation __instance) { if (__instance == _sending) throw new InvalidOperationException(Ours); }

        /// <summary>A formation can't even be looked at: under an order that is that order's failure, else nobody's, and then all end.</summary>
        private static void LookedAt()
        {
            var p = new Part();
            p.Guard(() => p.B.Say(Three.Select(s => p.Go(s, 60)).ToArray()));
            p.Told();
            _looked = p.B.Of(1);
            p.Guard(() => p.B.Now());
            _looked = null;
            Check.That("a formation under an order can't be looked at: only its order ends", p.Has(0) && p.Has(2) && p.Free(1) && p.Errors == 1 && p.Told().Count(t => t.Kind == "broken" && t.Formation == p.B.Name(1)) == 1, p.State(Three));
            _looked = p.B.Of(2);
            p.Guard(() => p.B.Say(p.Go(3, 60)));
            _looked = null;
            Check.That("the same as new words come in: the new order is given all the same", p.Has(0) && p.Has(3) && p.Free(2), p.State(0, 2, 3));
            p = new Part();
            p.Guard(() => p.B.Say(p.Go(0, 60), p.Go(1, 60)));
            _looked = p.B.Of(5);
            p.Guard(() => p.B.Now());
            _looked = null;
            Check.That("one under no order can't be looked at: that is outside any order, and all end", p.Free(0) && p.Free(1) && p.Errors == 1, p.State(0, 1, 5));
        }

        private static int _till;
        private static void Going() { if (_till > 0 && --_till == 0) throw new InvalidOperationException(Ours); }

        /// <summary>A move of eight men fails at the third: he and those before him have gone over and stay there, and I am told how many.</summary>
        private static void Halfway()
        {
            var p = new Part();
            p.Guard(() => p.B.Say(p.Go(0, 60), p.Go(1, 60)));
            p.Told();
            int[] men = { p.B.Of(0).CountOfUnits, p.B.Of(1).CountOfUnits };
            var heard = new List<Formation>();
            Action<Team, Formation> ear = (t, f) => heard.Add(f);
            p.B.Field.Own.OnFormationsChanged += ear;
            _till = 3;
            p.Guard(() =>
            {
                MyPart m = p.B.Book.Take(BattleAnswers.Read("{\"men\": [{\"from\": \"" + p.B.Name(0) + "\", \"to\": \"" + p.B.Name(1) + "\", \"men\": 8}]}", true), p.B.Mission.CurrentTime, p.B.Now());
                p.B.Hands.TakeMine(m, p.B.Now, p.B.Ground);
                p.B.Hands.Work(true);
            });
            _till = 0;
            p.B.Field.Own.OnFormationsChanged -= ear;
            int went = p.B.Of(1).CountOfUnits - men[1];
            string told = string.Join(" | ", p.Told().Where(t => t.Kind == "broken").Select(t => t.Text));
            Check.That("a move of men that fails at the third: three have gone over, both formations keep their orders", went == 3 && p.B.Of(0).CountOfUnits == men[0] - 3 && p.Has(0) && p.Has(1) && p.Errors == 1, went + " went, " + p.State(0, 1));
            Check.That("and the line says how many", told.Contains("3 men had gone over") && told.Contains("keep their orders"), told);
            Check.That("and the game is told that both formations have changed", heard.Contains(p.B.Of(0)) && heard.Contains(p.B.Of(1)), heard.Count + " times");
        }

        /// <summary>A formation that couldn't be looked at just now isn't gone: what I asked to be told of then waits.</summary>
        private static void NotKnown()
        {
            var p = new Part();
            p.Guard(() => p.B.Say(p.Go(0, 60), p.Go(1, 60)));
            var w = new BattleWatch();
            BattleAnswer a = BattleAnswers.Read("{\"tell\": [{\"when\": \"gone('" + p.B.Name(1) + "')\", \"say\": \"it is gone\"}]}", true);
            if (a.Tell.Count != 1) { Check.That("tell me when it is gone: the words are taken", false, string.Join("; ", a.Faults)); return; }
            w.Add(a.Tell[0], p.B.Mission.CurrentTime);
            _looked = p.B.Of(1);
            BattleMoment now = p.B.Now();
            _looked = null;
            Check.That("a formation that can't be looked at just now isn't gone", now.OwnBy(p.B.Name(1)) == null && w.Look(now).Count == 0, now.OwnBy(p.B.Name(1)) == null ? "told that it is gone" : "it was read");
            Check.That("one that isn't there is", w.Look(new BattleMoment { T = now.T }).Count == 1);
        }

        private static Formation _again;
        private static void Again(Formation f) { if (f != null && f == _again) throw new InvalidOperationException(Ours); }

        /// <summary>I have fallen and the game's AI has them all: those with an order are taken back one by one, and a failure at one doesn't leave the others with it.</summary>
        private static void Fallen()
        {
            var p = new Part();
            p.Guard(() => p.B.Say(Three.Select(s => p.Go(s, 60)).ToArray()));
            p.Told();
            foreach (int s in Three) MadeBattle.Set(p.B.Of(s), "IsAIControlled", true);
            _again = p.B.Of(1);
            p.Guard(() => p.B.Hands.TakeBack(Three.Select(p.B.Name).ToList()));
            _again = null;
            Check.That("after my fall one formation can't be taken back: the others are, with their orders", p.Has(0) && p.Has(2) && p.Free(1) && !p.B.Of(0).IsAIControlled && !p.B.Of(2).IsAIControlled && p.Errors == 1, p.State(Three));
        }

        /// <summary>Words of before the failure come in after it: they are refused, and not as if I had ordered the formation myself.</summary>
        private static void Before()
        {
            var p = new Part();
            float then = p.B.Mission.CurrentTime;
            _given = p.B.Of(1);
            p.Guard(() => p.B.Say(p.Go(1, 60)));
            _given = null;
            List<string> no = p.B.Book.Take(BattleAnswers.Read("{\"orders\": [" + p.Go(1, 80) + "]}", true), then, p.B.Now()).Refused;
            Check.That("words of before our failure: refused, for our failure and not for an order of mine", no.Count == 1 && no[0].Contains("our own code failed") && !no[0].Contains("yourself"), string.Join(" | ", no));
            p.B.Book.Hand(new[] { p.B.Name(1) }, then + 1);
            no = p.B.Book.Take(BattleAnswers.Read("{\"orders\": [" + p.Go(1, 80) + "]}", true), then, p.B.Now()).Refused;
            Check.That("and after an order of my own hand it is that one again", no.Count == 1 && no[0].Contains("you ordered it yourself"), string.Join(" | ", no));
            p.B.Book.Fight = false;
            p.Told();
            p.B.Book.Failed("left ballista", "left ballista at the gate tower", Broken.Engine, then + 2);
            string told = string.Join(" | ", p.Told().Select(t => t.Text));
            Check.That("an engine that couldn't be set before the siege: nothing is said of targets", told.Contains("our own code failed") && !told.Contains("targets"), told);
        }

        /// <summary>My own hand takes three formations, and calling the men of the second back from their machine fails.</summary>
        private static void CalledBack()
        {
            var p = new Part();
            p.Guard(() => p.B.Say(p.Go(3, 60)));
            var done = new List<int>();
            Type back = typeof(BattleHands).GetNestedType("CallBack", Any);
            var list = (System.Collections.IList)typeof(BattleHands).GetField("_back", Any).GetValue(p.B.Hands);
            for (int i = 0; i < 3; i++)
            {
                int n = i;
                object b = Activator.CreateInstance(back, true);
                back.GetField("Name", Any).SetValue(b, p.B.Name(n)); back.GetField("Said", Any).SetValue(b, p.B.Name(n) + ": push the ladder off");
                back.GetField("Do", Any).SetValue(b, (Action)(() => { if (n == 1) throw new InvalidOperationException(Ours); done.Add(n); }));
                list.Add(b);
            }
            p.Guard(() => p.B.Hands.GoBack());
            Check.That("calling men back fails for one of three: the others are called back, and orders of others go on", done.SequenceEqual(new[] { 0, 2 }) && p.Has(3) && p.Errors == 1, string.Join(" ", done) + ", " + p.State(3));
        }

        /// <summary>A move of men from one formation to another is an order too: when it fails, both keep what they had.</summary>
        private static void Moved()
        {
            var p = new Part();
            p.Guard(() => p.B.Say(p.Go(0, 60), p.Go(1, 60), p.Go(2, 60)));
            p.Told();
            int[] men = { p.B.Of(0).CountOfUnits, p.B.Of(1).CountOfUnits };
            _sending = p.B.Of(0);
            p.Guard(() =>
            {
                MyPart m = p.B.Book.Take(BattleAnswers.Read("{\"men\": [{\"from\": \"" + p.B.Name(0) + "\", \"to\": \"" + p.B.Name(1) + "\", \"men\": 5}]}", true), p.B.Mission.CurrentTime, p.B.Now());
                p.B.Hands.TakeMine(m, p.B.Now, p.B.Ground);
                p.B.Hands.Work(true);
            });
            _sending = null;
            List<MyTold> told = p.Told();
            Check.That("a move of men that fails: only the move is over, both formations keep their orders and their men", p.Has(0) && p.Has(1) && p.Has(2) && p.Errors == 1 && p.B.Of(0).CountOfUnits == men[0] && p.B.Of(1).CountOfUnits == men[1], p.State(Three) + "; " + string.Join(" | ", told.Select(t => t.Text)));
            Check.That("and the line says so", told.Any(t => t.Kind == "broken" && t.Text.Contains("both formations keep what they had")));
        }

        private static void Said()
        {
            var book = new BattleMyMen(MyLevel.Orders);
            book.Fight = true;
            book.Failed("left ballista", "left ballista: aim at their tower", Broken.Engine, 10);
            MyTold t = book.Told().Single();
            Check.That("an engine's order that fails", t.Formation == null && t.Text == "left ballista: our own code failed at \"aim at their tower\", so that order is over and it chooses its own targets again. The others go on.", t.Text);
        }
    }
}
