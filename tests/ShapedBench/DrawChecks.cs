using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using BannerlordAgents.Battle;
using HarmonyLib;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using Shape = TaleWorlds.MountAndBlade.ArrangementOrder.ArrangementOrderEnum;

namespace ShapedBench
{
    /// <summary>
    /// A line under my hand, in the made-up battle of OrderChecks: what an error in the screen's turn touches, how much of a picture the flags take, what I get when I let go, and F1 and F2 while I
    /// draw. There is no screen: the points and my look are put in by hand, and the flags themselves aren't put up. What is private or new is reached by its name, so that the same checks run on
    /// older code.
    /// </summary>
    internal static class DrawChecks
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private static readonly Type View = typeof(BattleShaped).Assembly.GetType("BannerlordAgents.Battle.ShapedView", true);

        internal static void All()
        {
            MadeBattle.Ready();
            Assembly.Load("TaleWorlds.MountAndBlade.View");
            Assembly.Load("TaleWorlds.MountAndBlade.GauntletUI");
            var h = new Harmony("draw.bench");
            void In(MethodBase m, string by) { if (m == null) throw new MissingMethodException(by); h.Patch(m, new HarmonyMethod(typeof(DrawChecks).GetMethod(by, Any))); }
            In(typeof(ShapedScene).GetMethod("Stand", Any), nameof(Ground));
            In(View.GetMethod("From", Any), nameof(Here));
            In(View.GetMethod("Show", Any), nameof(Unseen));
            try
            {
                Say("an error in the screen's turn", ScreenError);
                Say("a plan over several pictures", InTurns);
                Say("the flags while I draw", Pictures);
                Say("what each kind of work takes", Loads);
                Say("letting go", LetGo);
                Say("an agent's word while I draw", Others);
                Say("the other spacing while I draw", Spacing);
                Say("the game's drag put back to its beginning", Dragged);
            }
            finally { Set(null, "_now", null); h.UnpatchAll("draw.bench"); MadeBattle.Over(); }
        }

        private static void Say(string what, Action check)
        {
            _slow = 0;
            Set(null, "_now", null);
            try { check(); }
            catch (Exception e) { Check.That(what + ": runs to its end", false, OrderChecks.Told(e is TargetInvocationException && e.InnerException != null ? e.InnerException : e)); }
        }

        // ---------------------------------------------------------------- an error in the screen's turn

        /// <summary>The game's second thread may be going through the men: nobody is touched before the battle's own turn (battle-shaped.own-turn).</summary>
        private static void ScreenError()
        {
            foreach (bool drag in new[] { false, true })
            {
                var b = new MadeBattle();
                Formation f = b.Of(0);
                Give(b, f, 30, Shape.ShieldWall);
                ShapedHeld h = BattleShaped.On(f);
                if (drag)
                {
                    // a drag whose placer is missing: the first thing the drawing does with it throws
                    Set(null, "_now", Drawing(b, f, 10));
                    typeof(ShapedMenu).GetMethod("DrawPrefix", Any).Invoke(null, new object[] { null, false });
                }
                else typeof(ShapedMenu).GetMethod("Broke", Any).Invoke(null, new object[] { "a check", new InvalidOperationException("made up") });
                string what = drag ? "an error while I draw" : "an error in the order menu";
                Check.That(what + " touches nobody in the screen's turn", ReferenceEquals(BattleShaped.Now, b.Shaped) && h != null && ShapedDoors.All.Contains(h), BattleShaped.Now == null ? "all formations were given back to the game there" : null);
                Check.That(what + ": from then on the game is asked for the places", ShapedDoors.Of(f) == null);
                Frame(b);
                Check.That(what + ": the battle's next turn ends ours", BattleShaped.Now == null && ShapedDoors.All.Count == 0);
            }
        }

        // ---------------------------------------------------------------- the time of a picture

        /// <summary>The same places come out, whether a plan is worked out at once or in turns of a few hundred questions.</summary>
        private static void InTurns()
        {
            Type t = typeof(BattleShaped).Assembly.GetType("BannerlordAgents.Battle.ShapedMemory");
            Check.That("a plan can be worked out over several pictures", t != null);
            if (t == null) return;
            foreach (int men in new[] { 60, 300, 1000 })
            {
                var ask = new ShapedAsk { Line = Enumerable.Range(0, 241).Select(i => new[] { i * 0.5, 6 * Math.Sin(i * 0.5 / 20), 0 }).ToList(), Men = men, Across = 1.52, Deep = 1.56, Look = new[] { 0.0, 1 } };
                Func<double, double, bool> wood = (x, y) => { double u = x - 9 * Math.Floor(x / 9) - 4.5, v = y - 8 * Math.Floor(y / 8) - 4; return u * u + v * v > 1; };
                // a fence that only what is solid tells of, across the way back of most of them
                Func<double, double, double, double, bool> fence = (ax, ay, bx, by) => ax < 30 || ay > -9 == by > -9;
                var g = new Field { Here = wood, Clear = fence };
                ShapedResult whole = ShapedLine.Plan(ask, g, null);
                int once = g.Asked, turns = 0, most = 0;
                g = new Field { Here = wood, Clear = fence };
                object known = Activator.CreateInstance(t, Any, null, new object[] { g }, null);
                ShapedResult r = null;
                for (bool goes = true; goes && turns < 100; turns++)
                {
                    int from = g.Asked;
                    t.GetMethod("Turn", Any).Invoke(known, new object[] { (Func<bool>)(() => g.Asked - from < 400) });
                    // broken off as soon as the time is up; older code went on to the end
                    try { r = ShapedLine.Plan(ask, (IShapedGround)known, null); }
                    catch (Exception e) when (e.GetType().Name == "ShapedLate") { }
                    goes = (bool)t.GetProperty("Short", Any).GetValue(known);
                    most = Math.Max(most, g.Asked - from);
                }
                bool same = r.Places.Count == whole.Places.Count && r.Places.Zip(whole.Places, (p, q) => p.X == q.X && p.Y == q.Y && p.Row == q.Row && p.Waits == q.Waits).All(x => x);
                Check.That("a plan for " + men + " men in turns: the same places, and no question twice", same && most <= 416 && g.Asked <= once, turns + " turns, " + most + " questions at most in one; " + g.Asked + " in all, " + once + " at once");
                // half a metre more of the line: nearly all of it is known
                int before = g.Asked;
                ask.Line.Add(new[] { 120.5, 6 * Math.Sin(120.5 / 20), 0 });
                t.GetMethod("Turn", Any).Invoke(known, new object[] { null });
                ShapedLine.Plan(ask, (IShapedGround)known, null);
                Check.That("a plan for " + men + " men, the line half a metre longer: most of the ground is known already", g.Asked - before < 0.7 * once, (g.Asked - before) + " new questions of " + once);
            }
        }

        /// <summary>Each question takes 20 millionths of a second: a line for 300 men would hold up one picture for a long time. No picture gets more of it than its share.</summary>
        private static void Pictures()
        {
            var b = new MadeBattle();
            Formation f = Men(b, 0, 300);
            object v = Drawing(b, f, 60);
            _slow = 20;
            List<int> asked = Until(b, v);
            Check.That("300 men, while I draw: the flags of a line take several pictures, none of them more than its share", asked.Count > 1 && asked.Max() <= 300, asked.Count + " pictures, " + asked.Max() + " questions at most in one, " + asked.Sum() + " in all");
            var parts = (List<ShapedPart>)Get(v, "_parts");
            Check.That("300 men, while I draw: in the end each has his flag", parts != null && parts.Count == 1 && parts[0].Plan.Places.Count >= 300, parts == null ? "no plan" : parts[0].Plan.Places.Count);
            // what the screen's part of it takes stands in the log as well
            MethodInfo took = typeof(BattleShaped).GetMethod("Took", Any);
            took?.Invoke(b.Shaped, new object[] { 500.0 });
            Frame(b);
            Check.That("the longest picture counts the screen's part of the drawing", took != null && (double)Get(b.Shaped, "_worst") >= 500);
        }

        /// <summary>The log says at the battle's end what drawing, giving and laying anew took in their worst picture, each by itself, and how often each took more than its share.</summary>
        private static void Loads()
        {
            MethodInfo times = typeof(BattleShaped).GetMethod("Times", Any);
            Check.That("the log tells drawing, giving and laying anew apart", times != null);
            if (times == null) return;
            var b = new MadeBattle();
            Formation f = Men(b, 0, 60);
            double Worst(string load) => (double)Get(Get(b.Shaped, load), "_worst");
            int Over(string load) => (int)Get(Get(b.Shaped, load), "_over");
            object v = Drawing(b, f, 60);
            _slow = 40;
            int pictures = Until(b, v).Count;
            double drew = Worst("_draws");
            Check.That("the flags of a line count as drawing and nothing else", drew > 4 && Over("_draws") > 0 && Over("_draws") <= pictures && Worst("_gives") == 0 && Worst("_lays") == 0, times.Invoke(b.Shaped, null));
            Set(null, "_now", null);
            Give(b, f, 60, Shape.Line);
            _slow = 0;
            Frame(b);
            double gave = Worst("_gives");
            Check.That("a line that is given counts as giving", gave > 4 && Over("_gives") == 1 && Worst("_draws") == drew && Worst("_lays") == 0, times.Invoke(b.Shaped, null));
            Men(b, 0, 90);
            _slow = 40;
            for (int i = 0; i < 300 && Worst("_lays") == 0; i++) Frame(b);
            Check.That("ten and more who come: the line laid anew counts by itself, its places with it", Worst("_lays") > 4 && Over("_lays") >= 1 && Worst("_gives") == gave && BattleShaped.On(f)?.Plan.Places.Count >= 90, times.Invoke(b.Shaped, null));
        }

        /// <summary>What I let go of is what the flags showed (battle-shaped.preview).</summary>
        private static void LetGo()
        {
            var b = new MadeBattle();
            Formation f = Men(b, 0, 120);
            object v = Drawing(b, f, 50);
            Until(b, v);
            ShapedResult shown = ((List<ShapedPart>)Get(v, "_parts"))[0].Plan;
            int before = _asked;
            Call(v, "Let");
            for (int i = 0; i < 4; i++) Frame(b);
            ShapedHeld on = BattleShaped.On(f);
            Check.That("I let go and nothing has changed: they get the very places the flags showed, and nothing is worked out again", on != null && ReferenceEquals(on.Plan, shown) && _asked == before, on == null ? "they stand along no line" : (_asked - before) + " questions more");

            // twenty metres more in the last moment
            b = new MadeBattle();
            f = Men(b, 0, 120);
            v = Drawing(b, f, 50);
            Until(b, v);
            var line = (List<double[]>)Get(v, "_line");
            for (double x = 50.5; x <= 70; x += 0.5) line.Add(new[] { x, 0, 0 });
            _slow = 20;
            Call(v, "Let");
            for (int i = 0; i < 40 && BattleShaped.On(f) == null; i++) Frame(b);
            on = BattleShaped.On(f);
            Check.That("I let go farther on than the flags had got: the line goes to where I let go", on != null && Math.Abs(on.Plan.Length - 70) < 1, on == null ? "they stand along no line" : on.Plan.Length.ToString("0.0") + " m");
        }

        /// <summary>The flags take all the time there is; an agent's word gets its turn all the same.</summary>
        private static void Others()
        {
            // older code asked for the flags less often, and in another way
            MethodInfo ask = View.GetMethod("Ask", Any);
            if (ask == null) return;
            var b = new MadeBattle();
            Formation f = Men(b, 0, 300);
            object v = Drawing(b, f, 60);
            _slow = 40;
            bool done = false;
            b.Shaped.Next("a check", () => done = true, null);
            int pictures = 0;
            for (; pictures < 6 && !done; pictures++) { ask.Invoke(v, null); Frame(b); }
            Check.That("while I draw an agent's word waits no longer than a few pictures", done, pictures + " pictures");
        }

        // ---------------------------------------------------------------- F1 and F2 while I draw

        private static void Spacing()
        {
            var b = new MadeBattle();
            Formation f = b.Of(0);
            ShapedMenu.Choose(Shape.ShieldWall);
            Give(b, f, 30, Shape.ShieldWall);
            ShapedHeld was = BattleShaped.On(f);
            object v = Drawing(b, f, 20);
            Set(null, "_now", v);
            Until(b, v);
            double close = ((List<ShapedPart>)Get(v, "_parts"))[0].Ask.Across;
            ShapedMenu.Choose(Shape.Line);
            for (int i = 0; i < 3; i++) Frame(b);
            Check.That("F2 while I draw: nobody who stands along another line is laid out anew", was != null && ReferenceEquals(BattleShaped.On(f), was) && was.Shape == Shape.ShieldWall);
            Check.That("F2 while I draw: the drawing goes on", (bool)Get(v, "_drawing") && ((List<double[]>)Get(v, "_line")).Count > 30);
            for (int i = 0; i < 20 && !(((List<ShapedPart>)Get(v, "_parts"))?[0].Ask.Across > close + 0.1); i++) { Next(b, v); Frame(b); }
            Check.That("F2 while I draw: the flags show the wider spacing", ((List<ShapedPart>)Get(v, "_parts"))[0].Ask.Across > close + 0.1);
            Call(v, "Let");
            for (int i = 0; i < 4; i++) Frame(b);
            Check.That("and letting go gives that line in the wider spacing", BattleShaped.On(f)?.Shape == Shape.Line && Math.Abs(BattleShaped.On(f).Plan.Length - 20) < 1);
            // with nothing under my hand it is the other spacing for the line they stand along (battle-shaped.other-spacing)
            ShapedMenu.Choose(Shape.ShieldWall);
            for (int i = 0; i < 4; i++) Frame(b);
            Check.That("F1 with nothing under my hand: the same line in the closer spacing", BattleShaped.On(f)?.Shape == Shape.ShieldWall && Math.Abs(BattleShaped.On(f).Plan.Length - 20) < 1);
        }

        /// <summary>A camera mod calls the game's Reset after every order of the menu, and the game thinks the button is up.</summary>
        private static void Dragged()
        {
            Check.That("the game's drag is found", ShapedMenu.Install());
            var b = new MadeBattle();
            object v = Drawing(b, b.Of(0), 20);
            Set(null, "_now", v);
            OrderController menu = b.Mission.PlayerTeam.PlayerOrderController;
            menu.ClearSelectedFormations();            // so that nothing asks the screen what lies under the cursor
            Type placer = Assembly.Load("TaleWorlds.MountAndBlade.View").GetType("TaleWorlds.MountAndBlade.View.MissionViews.Order.OrderTroopPlacer", true);
            object p = FormatterServices.GetUninitializedObject(placer);
            GC.SuppressFinalize(p);
            Set(p, "_orderController", menu);
            bool Down() => (bool)Get(p, "_isMouseDown") && (bool)Get(p, "_formationDrawingMode");
            void Again() { Set(p, "_isMouseDown", true); Set(p, "_formationDrawingMode", true); placer.GetMethod("Reset", Any).Invoke(p, null); }
            Again();
            Check.That("while I draw the game's drag goes on when somebody puts it back to its beginning", Down());
            Set(v, "_drawing", false);
            Again();
            Check.That("once the drawing is over it ends as always", !Down());
        }

        // ---------------------------------------------------------------- a drawing without a screen

        private static int _asked, _slow;
        /// <summary>Flat ground everywhere. _slow: what a question costs, in millionths of a second.</summary>
        private static bool Ground(ref double __3, ref bool __result)
        {
            _asked++;
            if (_slow > 0) { long from = Stopwatch.GetTimestamp(); while ((Stopwatch.GetTimestamp() - from) * 1000000.0 / Stopwatch.Frequency < _slow) { } }
            __3 = 0;
            __result = true;
            return false;
        }
        private static bool Here(ref double[] __result) { __result = new double[] { 10, -60, 0 }; return false; }
        private static bool Unseen() => false;

        /// <summary>A line of so many metres under my hand, for this formation, looking north.</summary>
        private static object Drawing(MadeBattle b, Formation f, double metres)
        {
            foreach (Agent a in f.GetUnitsWithoutDetachedOnes().ToList()) MadeBattle.Set(a, "_health", 100f);
            OrderController c = b.Mission.PlayerTeam.PlayerOrderController;
            c.ClearSelectedFormations();
            c.SelectFormation(f);
            if (!c.SelectedFormations.Contains(f)) throw new InvalidOperationException("the game's menu doesn't let me choose " + b.Name(f.Index));
            object v = Activator.CreateInstance(View, Any, null, new object[] { b.Shaped }, null);
            Set(v, "Mission", b.Mission);
            var line = (List<double[]>)Get(v, "_line");
            for (double x = 0; x <= metres; x += 0.5) line.Add(new[] { x, 0, 0 });
            Set(v, "_lookX", 0.0);
            Set(v, "_lookY", (double)line.Count);
            Set(v, "_drawing", true);
            return v;
        }

        /// <summary>The flags are worked on in this picture's turn of the battle.</summary>
        private static void Next(MadeBattle b, object v) => b.Shaped.Next("a check", () => Call(v, "Preview"), null, true);

        /// <summary>Picture after picture until there is a plan for the line; how often the ground was asked in each.</summary>
        private static List<int> Until(MadeBattle b, object v)
        {
            var asked = new List<int>();
            while (asked.Count < 200 && Get(v, "_parts") == null) { int from = _asked; Next(b, v); Frame(b); asked.Add(_asked - from); }
            return asked;
        }

        private static void Give(MadeBattle b, Formation f, double metres, Shape shape)
        {
            MethodInfo m = typeof(BattleShaped).GetMethod("Work", Any);
            object[] p = m.GetParameters().Select(x => x.HasDefaultValue ? x.DefaultValue : null).ToArray();
            p[0] = new List<Formation> { f }; p[1] = new List<double[]> { new double[] { 0, 30, 0 }, new[] { metres, 30, 0.0 } }; p[2] = shape; p[3] = new[] { 0.0, 1 };
            b.Shaped.Give((List<ShapedPart>)m.Invoke(b.Shaped, p), shape);
        }

        private static Formation Men(MadeBattle b, int slot, int men)
        {
            Formation f = b.Of(slot);
            while (f.CountOfUnits < men) b.Join(f, new Vec3(f.CountOfUnits % 10, -5 - f.CountOfUnits / 10), new Vec3(0, 1), false, false, true);
            return f;
        }

        private static void Frame(MadeBattle b)
        {
            MadeBattle.Set(b.Mission, "_cachedMissionTime", b.Mission.CurrentTime + 0.02f);
            b.Shaped.OnMissionTick(0.02f);
        }

        // ---------------------------------------------------------------- by name

        private static void Call(object o, string name) => o.GetType().GetMethod(name, Any).Invoke(o, null);

        /// <summary>null: a field of the view's class itself.</summary>
        private static FieldInfo Named(object o, string name)
        {
            for (Type t = o == null ? View : o.GetType(); t != null; t = t.BaseType) if ((t.GetField(name, Any) ?? t.GetField("<" + name + ">k__BackingField", Any)) is FieldInfo f) return f;
            throw new MissingFieldException((o == null ? View : o.GetType()).Name, name);
        }
        private static void Set(object o, string name, object value) => Named(o, name).SetValue(o, value);
        private static object Get(object o, string name) => Named(o, name).GetValue(o);
    }
}
