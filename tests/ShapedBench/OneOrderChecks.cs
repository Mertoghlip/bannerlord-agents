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
            h.Patch(typeof(BattleField).GetMethod("Moment", Any), new HarmonyMethod(typeof(OneOrderChecks).GetMethod(nameof(Reading), Any)));
            h.Patch(typeof(BattleHands).GetMethod("Turn", Any), new HarmonyMethod(typeof(OneOrderChecks).GetMethod(nameof(Watching), Any)));
            try { AsGiven(); AsLookedAfter(); Guards(); Third(); Unreadable(); Taking(); Said(); }
            finally { h.UnpatchAll("one.order.bench"); _given = _watched = null; _field = false; MadeBattle.Over(); }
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
                B.Hands.Broke = (name, said, formation, e) => (bool)typeof(BattleMine).GetMethod("Broke", Any).Invoke(Mine, new object[] { name, said, formation, e });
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

        private static void Said()
        {
            var book = new BattleMyMen(MyLevel.Orders);
            book.Failed("left ballista", "left ballista: aim at their tower", false, 10);
            MyTold t = book.Told().Single();
            Check.That("an engine's order that fails", t.Formation == null && t.Text == "left ballista: our own code failed at \"aim at their tower\", so that order is over and it chooses its own targets again. The others go on.", t.Text);
        }
    }
}
