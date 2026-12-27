using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Reflection;
using BannerlordAgents.Battle;
using HarmonyLib;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace ShapedBench
{
    /// <summary>
    /// What a line needs to know of a castle's ground is looked for a part in each picture (battle-shaped.way-in-steps), also for an order that follows another, for a step of a written one, and for a wall
    /// named alone. Each question to the ground is made slow here: a picture has time for one share of them, or two. What is new is reached by its name, so that the same checks run on older code.
    /// </summary>
    internal static class StepsChecks
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        internal static void All()
        {
            MadeBattle.Ready();
            var h = new Harmony("steps.bench");
            var by = new HarmonyMethod(typeof(StepsChecks).GetMethod(nameof(Asked), Any));
            h.Patch(typeof(ShapedCastle).GetNestedType("Route", Any).GetMethod("Next", Any), by);
            // the search for an outer edge goes from cell to cell; older code did it all in one call
            MethodInfo edge = typeof(ShapedCastle).GetNestedTypes(Any).FirstOrDefault(t => t.Name.StartsWith("<Follow>"))?.GetMethod("MoveNext", Any);
            if (edge != null) h.Patch(edge, by);
            h.Patch(typeof(BattleHands).GetMethod("Apply", Any), new HarmonyMethod(typeof(StepsChecks).GetMethod(nameof(Applied), Any)));
            try
            {
                Say("a wall's outer edge", Edge);
                Say("a line given as \"then\"", Then);
                Say("a line given by a step", Step);
                Say("a written order that begins with a line", First);
                Say("a wall named alone", Alone);
                Say("a question about a wall named alone", Question);
                Say("a wall named alone while the castle is looked through", Later);
            }
            finally { _slow = false; _whose = null; h.UnpatchAll("steps.bench"); MadeBattle.Over(); }
        }

        private static void Say(string what, Action check)
        {
            _slow = false;
            try { check(); }
            catch (Exception e) { Check.That(what + ": runs to its end", false, OrderChecks.Told(e is TargetInvocationException && e.InnerException != null ? e.InnerException : e)); }
            _slow = false;
        }

        // ---------------------------------------------------------------- how much in one picture

        private static bool _slow;
        private static int _asked;
        /// <summary>One knot or cell more is looked at. 32 of them take a little longer than an order may take of a picture.</summary>
        private static void Asked()
        {
            _asked++;
            if (!_slow) return;
            long from = Stopwatch.GetTimestamp();
            while ((Stopwatch.GetTimestamp() - from) * 1000000.0 / Stopwatch.Frequency < 35) { }
        }

        private static Formation _whose;
        private static int _given;
        /// <summary>An order goes to the men of the formation that is watched.</summary>
        private static void Applied(Formation __0) { if (ReferenceEquals(__0, _whose)) _given++; }

        /// <summary>So much at most in one picture: two shares of 32, and a little.</summary>
        private const int Share = 100;

        private sealed class Count
        {
            internal int Pictures, Most, All;
            internal bool Done;
            /// <summary>It took more than one picture may ask, and none asked more.</summary>
            internal bool Shared => Done && All > Share && Most <= Share;
            public override string ToString() => (Done ? "" : "it never comes to its end; ") + All + " looked at in " + Pictures + " pictures, " + Most + " at most in one";
        }

        /// <summary>Picture after picture, until that is so.</summary>
        private static Count Until(Func<bool> done, Action picture)
        {
            var c = new Count();
            _slow = true;
            for (int n = 0; n < 4000 && !done(); n++)
            {
                _asked = 0;
                picture();
                if (_asked > 0) c.Pictures++;
                c.Most = Math.Max(c.Most, _asked);
                c.All += _asked;
            }
            _slow = false;
            c.Done = done();
            return c;
        }

        // ---------------------------------------------------------------- orders

        /// <summary>A line from place to place on the map, in the army's own metres.</summary>
        private static string Along(MadeBattle b, params double[] way)
        {
            var l = new List<string>();
            for (int i = 0; i + 1 < way.Length; i += 2) l.Add("[" + string.Join(", ", b.Ground.FromMap(way[i], way[i + 1]).Select(v => v.ToString("0.00", CultureInfo.InvariantCulture))) + "]");
            return "\"along\": [" + string.Join(", ", l) + "], \"shape\": \"line\"";
        }

        /// <summary>From the east wall round to the north wall, over two corners.</summary>
        private static string Wall(MadeBattle b) => Along(b, 18, -15, -15, 18);
        private static string Yard(MadeBattle b, double y) => Along(b, -8, y, 4, y);

        private static bool Up(Formation f) => BattleShaped.On(f)?.Plan.Places.Any(p => p.Row == 0 && p.Z > 4) == true;

        /// <summary>An answer of my lieutenant's as it comes in a battle: its orders wait for their turn, and nothing is hurried.</summary>
        private static void Ask(MadeBattle b, string order)
        {
            BattleAnswer a = BattleAnswers.Read("{\"guards\": true, \"orders\": [" + order + "]}", true);
            b.Hands.TakeMine(b.Book.Take(a, b.Mission.CurrentTime, b.Now()), b.Now, b.Ground);
        }

        private static void Then()
        {
            MadeBattle b = WallEdgeChecks.InCastle(6);
            Formation f = b.Of(4), another = b.Of(5);
            string no = OrderChecks.Given(b.Say(MadeBattle.Order(b.Name(4), Yard(b, -10) + ", \"then\": {\"do\": \"shape\", " + Wall(b) + "}")), 1);
            if (no != null || BattleShaped.On(f) == null) { Check.That("a line in the yard, and one along the walls after it", false, no ?? "they stand along no line"); return; }
            b.Walk(f);
            Watch(f);
            string meanwhile = "there was no picture in which it waited";
            bool tried = false;
            Count c = Until(() => Up(f), () =>
            {
                b.Frame(0.02f);
                if (_asked == 0 || tried || Up(f)) return;
                tried = true;
                // it has arrived, and the way along the walls is looked for: they stand where they stood, even pushed aside, and another formation gets its order
                int asked = _asked;
                meanwhile = BattleShaped.On(f) == null ? "it has left its line" : OrderChecks.Given(b.Say(MadeBattle.Order(b.Name(5), Yard(b, 8))), 1) ?? (BattleShaped.On(another) == null ? "the other one got no line" : null);
                b.Shift(f, 0, 6);
                _asked = asked;
            });
            Check.That("a line given as \"then\": its way along the walls is looked for a part in each picture", c.Shared, c);
            Check.That("until it is known they stand along their line, and another formation gets its order", meanwhile == null, meanwhile);
            Once(b, f, "it is given once, and they go on with it", c);
        }

        /// <summary>
        /// The order went to the men once since they arrived, and not again in the six seconds after it. The line itself is laid once more only when places over the yard beside it weren't known yet as it
        /// was given (Blind); from then on it stands.
        /// </summary>
        private static void Once(MadeBattle b, Formation f, string what, Count c)
        {
            ShapedHeld on = BattleShaped.On(f);
            bool wrong = false;
            int laid = 0;
            for (int i = 0; i < 60; i++)
            {
                bool blind = on?.Blind == true;           // asked before: the mark is taken off as the line is laid once more
                b.Frame(0.1f);
                ShapedHeld now = BattleShaped.On(f);
                if (ReferenceEquals(now, on)) continue;
                laid++;
                wrong |= !blind;
                on = now;
            }
            _whose = null;
            Check.That(what, c.Done && on != null && _given == 1 && !wrong && laid <= 1 && b.Hands.Holds(4), (c.Done ? "" : "it was never given; ") + "given " + _given + " times, laid once more " + laid + " times" + (wrong ? ", without need" : "")
                + (on == null ? "; they stand along no line" : "") + (b.Hands.Holds(4) ? "" : "; nobody holds the order"));
        }

        /// <summary>From here on it is counted how often this formation is given an order.</summary>
        private static void Watch(Formation f) { _whose = f; _given = 0; }

        private static string Written(string name, string below, string above) => "{\"name\": \"" + name + "\", \"does\": \"a line, and one along the walls\", \"start\": \"" + (below == null ? "above" : "below") + "\", \"steps\": {"
            + (below == null ? "" : "\"below\": {\"order\": {\"do\": \"shape\", " + below + "}, \"rules\": [{\"if\": \"done\", \"go_on\": \"above\"}]}, ")
            + "\"above\": {\"order\": {\"do\": \"shape\", " + above + "}, \"rules\": [{\"if\": \"enemies == 0\", \"end\": \"nobody is left\"}]}}}";

        private static bool Kept(MadeBattle b, string name, string definition)
        {
            b.Hands.Keep(name, definition);
            string told = string.Join(" | ", b.Hands.TakeTold());
            if (told.Contains("can be used")) return true;
            Check.That("the written order \"" + name + "\" can be used", false, told);
            return false;
        }

        private static void Step()
        {
            MadeBattle b = WallEdgeChecks.InCastle(6);
            Formation f = b.Of(4);
            if (!Kept(b, "up the wall", Written("up the wall", Yard(b, -10), Wall(b)))) return;
            string no = OrderChecks.Given(b.Say("{\"formation\": \"" + b.Name(4) + "\", \"do\": \"rules\", \"order\": \"up the wall\"}"), 1);
            if (no != null || BattleShaped.On(f) == null) { Check.That("a written order whose first step is a line in the yard", false, no ?? "they stand along no line"); return; }
            b.Walk(f);
            Watch(f);
            Count c = Until(() => Up(f), () => b.Frame(0.02f));
            Check.That("a line given by the next step of a written order: its way along the walls is looked for a part in each picture", c.Shared, c);
            Once(b, f, "the step's line is given once, and its rules go on", c);
        }

        private static void First()
        {
            MadeBattle b = WallEdgeChecks.InCastle(6);
            Formation f = b.Of(4);
            if (!Kept(b, "along the wall", Written("along the wall", null, Wall(b)))) return;
            Ask(b, "{\"formation\": \"" + b.Name(4) + "\", \"do\": \"rules\", \"order\": \"along the wall\"}");
            Count c = Until(() => Up(f), () => b.Frame(0.02f));
            Check.That("a written order that begins with a line along the walls: the way is looked for before its turn, a part in each picture", c.Shared, c);
            List<string> told = b.Hands.TakeTold();
            Check.That("and it is told once that it is given", told.Count(t => t.EndsWith(": given")) == 1, string.Join(" | ", told));
        }

        // ---------------------------------------------------------------- one place named alone

        /// <summary>The one place with a name on this field lies on the east wall now.</summary>
        private static MadeBattle Named()
        {
            MadeBattle b = WallEdgeChecks.InCastle(6);
            b.Hands.Spots = n => BattleText.Same(n, MadeBattle.Ridge) ? new BattleStand { Kind = "place", At = new WorldPosition(b.Mission.Scene, UIntPtr.Zero, new Vec3(18, 0), false), Dir = new Vec2(1, 0), Width = 20 } : null;
            return b;
        }

        private const string Ridge = "\"along\": \"" + MadeBattle.Ridge + "\", \"shape\": \"line\"";

        private static void Alone()
        {
            MadeBattle b = Named();
            Formation f = b.Of(4);
            Ask(b, MadeBattle.Order(b.Name(4), Ridge));
            Count c = Until(() => Up(f), () => b.Frame(0.02f));
            Check.That("a wall named alone: its outer edge is looked for a part in each picture", c.Shared, c);
            double wide = BattleShaped.On(f)?.Plan.Length ?? 0;
            Check.That("and they stand along it, as wide as the place is", Up(f) && Math.Abs(wide - 20) < 2.5, wide.ToString("0.0") + " m");
        }

        private static void Question()
        {
            MadeBattle b = Named();
            BattleOrder o = BattleAnswers.Read("{\"orders\": [" + MadeBattle.Order(b.Name(4), Ridge) + "]}").Orders.Single();
            BattleLineTold t = null;
            int later = 0;
            Count c = Until(() => t != null, () => { b.Frame(0.02f); t = b.Hands.AskLine(o); if (t == null) later++; });
            Check.That("a question about a wall named alone: \"not yet\" until its edge is known, a part in each picture", c.Shared && later > 0 && t.Why == null && t.Places > 0, c + ", " + later + " times not yet; " + (t?.Why ?? t?.Places + " places"));
        }

        /// <summary>Given before the walls are known, it is worked out once more as soon as they are.</summary>
        private static void Later()
        {
            MadeBattle b = Named();
            Formation f = b.Of(4);
            object castle = typeof(BattleShaped).GetField("_castle", Any).GetValue(b.Shaped);
            MadeBattle.Set(b.Shaped, "_castle", null);
            MadeBattle.Set(b.Shaped, "_reads", true);
            string no = OrderChecks.Given(b.Say(MadeBattle.Order(b.Name(4), Ridge)), 1);
            ShapedHeld before = BattleShaped.On(f);
            if (no != null || before == null) { Check.That("a line along the ridge while the castle is still read", false, no ?? "they stand along no line"); return; }
            MadeBattle.Set(b.Shaped, "_castle", castle);
            Count c = Until(() => BattleShaped.On(f) is ShapedHeld h && !ReferenceEquals(h, before) && !h.Blind, () => b.Frame(0.1f));
            Check.That("a wall named alone while the castle was looked through: laid once more, its edge is looked for a part in each picture", c.Shared && Up(f), c);
        }

        // ---------------------------------------------------------------- the search itself

        private static void Edge()
        {
            double Far(double x, double y) => Math.Sqrt(x * x + y * y);
            var tower = new MadeCastle(50, (x, y) => Far(x, y) < 8 ? 8 : Far(x, y) > 8.8 ? 0 : double.NaN, (x, y) => Far(x, y) < 8.4, new List<double[]>());
            foreach (KeyValuePair<string, KeyValuePair<ShapedCastle, double[]>> p in new Dictionary<string, KeyValuePair<ShapedCastle, double[]>>
            {
                ["a square castle's walls"] = new KeyValuePair<ShapedCastle, double[]>(MadeCastle.Square(6).Castle, new double[] { 18, 0, 6 }),
                ["a round tower 16 m wide"] = new KeyValuePair<ShapedCastle, double[]>(tower.Castle, new double[] { 0, 0, 8 })
            })
            {
                double[] at = p.Value.Value;
                List<double[]> whole = p.Value.Key.Outer(at[0], at[1], at[2]);
                object search = typeof(ShapedCastle).GetMethod("OutlineAt", Any)?.Invoke(p.Value.Key, new object[] { at[0], at[1], at[2] });
                if (search == null) { Check.That("the outer edge of " + p.Key + " can be looked for a little in each picture", false, "there is no such search"); continue; }
                MethodInfo work = search.GetType().GetMethod("Work", Any);
                int Looked() => (int)search.GetType().GetProperty("Looked", Any).GetValue(search);
                int calls = 0, most = 0, had = 0;
                for (bool goes = true; goes && calls < 100000; calls++) { goes = !(bool)work.Invoke(search, new object[] { (Func<bool>)(() => false) }); most = Math.Max(most, Looked() - had); had = Looked(); }
                var slowly = (List<double[]>)search.GetType().GetProperty("Way", Any).GetValue(search);
                bool same = whole != null && slowly != null && slowly.Count == whole.Count && slowly.Zip(whole, (a, b) => a[0] == b[0] && a[1] == b[1] && a[2] == b[2]).All(x => x);
                Check.That("the outer edge of " + p.Key + ", looked for a little in each picture: the same edge", same && whole.Count > 20 && calls > 10 && most <= 32, (whole?.Count ?? 0) + " and " + (slowly?.Count ?? 0) + " points, " + calls + " pictures, at most " + most + " looked at in one");
            }
        }
    }
}
