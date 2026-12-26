using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using BannerlordAgents.Battle;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using Shape = TaleWorlds.MountAndBlade.ArrangementOrder.ArrangementOrderEnum;

namespace ShapedBench
{
    /// <summary>One man of a made-up formation: only what the game's line formation asks of him.</summary>
    internal sealed class Man : IFormationUnit
    {
        internal readonly int No;
        internal Man(int no) { No = no; FormationFileIndex = FormationRankIndex = -1; }
        public IFormationArrangement Formation => null;
        public int FormationFileIndex { get; set; }
        public int FormationRankIndex { get; set; }
        public IFormationUnit FollowedUnit => null;
        public bool IsShieldUsageEncouraged => false;
        public bool IsPlayerUnit => false;
    }

    /// <summary>Ground without walls: a man can stand wherever this says so.</summary>
    internal sealed class Plain : IShapedGround
    {
        internal Func<double, double, bool> Here = (x, y) => true;
        internal int Asked;
        public bool Stand(double x, double y, double near, out double z) { Asked++; z = 0; return Math.Abs(near) <= 1.2 && Here(x, y); }
        public bool Free(double ax, double ay, double az, double bx, double by, double bz) => true;
        public bool Held(double x, double y, double z) => false;
    }

    internal static class LineChecks
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        internal static void All()
        {
            Assembly.Load("TaleWorlds.MountAndBlade.View");
            Assembly.Load("TaleWorlds.MountAndBlade.GauntletUI");
            Check.That("each of the game's questions about a man's place is found and answered", ShapedDoors.Install(), ShapedDoors.Fault);
            Check.That("the order menu and the drag are found", ShapedMenu.Install());
            Files();
            Falls("a straight line, one rank", 100, Straight(120), 0.76, 0.76, Shape.ShieldWall);
            Falls("a straight line, several ranks", 200, Straight(40), 1.52, 1.56, Shape.Line);
            Falls("an arc", 300, Arc(20, 200), 0.76, 0.76, Shape.ShieldWall);
            Falls("an arc in line", 120, Arc(20, 200), 1.52, 1.56, Shape.Line);
            Falls("a line with a hole in it", 150, Straight(60), 0.76, 0.76, Shape.ShieldWall, (x, y) => !(x > 20 && x < 32));
            Falls("ground that ends close behind", 90, Straight(30), 0.76, 0.76, Shape.ShieldWall, (x, y) => y > -1 && y < 1 || y < -20);
            Falls("ten men", 10, Straight(60), 0.76, 0.76, Shape.ShieldWall);
            Falls("one man", 1, Straight(10), 0.76, 0.76, Shape.ShieldWall);
            Falls("a thousand men", 1000, Arc(60, 180), 0.76, 0.76, Shape.ShieldWall);
        }

        private static List<double[]> Straight(double l) => new List<double[]> { new double[] { 0, 0, 0 }, new[] { l, 0, 0.0 } };
        private static List<double[]> Arc(double r, double degrees)
        {
            var l = new List<double[]>();
            for (int i = 0; i <= 60; i++) { double a = Math.PI / 180 * (i / 60.0 * degrees - degrees / 2); l.Add(new[] { r * Math.Sin(a), r * Math.Cos(a), 0 }); }
            return l;
        }

        /// <summary>The places laid into files and ranks: each once, and a man of the second row behind the one he stands behind.</summary>
        private static void Files()
        {
            foreach (int men in new[] { 7, 60, 200, 431 })
            {
                var g = new Plain { Here = (x, y) => !(x > 10 && x < 14) };
                ShapedResult r = Plan(men, Straight(40), 0.76, 0.76, g);
                int front = r.Places.Count(p => p.Row == 0);
                ShapedFiles l = ShapedFiles.Lay(r.Places, front);
                var seen = new HashSet<int>();
                int behind = 0, off = 0;
                for (int k = 0; k < l.Ranks; k++) for (int f = 0; f < l.Files; f++)
                    {
                        int i = l.At(f, k);
                        if (i < 0) continue;
                        if (!seen.Add(i)) behind = -10000;
                        int b = l.At(f, k - 1);
                        if (k > 0 && b >= 0 && !r.Places[i].Waits) { behind++; if (Math.Abs(r.Places[i].Along - r.Places[b].Along) > 1.6) off++; }
                    }
                Check.That(men + " men: every place has its file and rank, once", seen.Count == r.Places.Count && behind >= 0, seen.Count + " of " + r.Places.Count);
                Check.That(men + " men: whoever stands behind another stands close behind him", off <= behind / 20, off + " of " + behind + " more than 1.6 m to the side");
            }
        }

        private static ShapedResult Plan(int men, List<double[]> line, double across, double deep, IShapedGround g)
            => ShapedLine.Plan(new ShapedAsk { Line = line, Men = men, Across = across, Deep = deep, Look = new double[] { 0, 1 } }, g, null);

        // ---------------------------------------------------------------- the game's own line formation on our places

        private static void Falls(string what, int men, List<double[]> line, double across, double deep, Shape shape, Func<double, double, bool> here = null)
        {
            var g = new Plain();
            if (here != null) g.Here = here;
            var t = Stopwatch.StartNew();
            ShapedResult r = Plan(men, line, across, deep, g);
            double planned = t.Elapsed.TotalMilliseconds;
            Check.That(what + ": a place for every man", r.Why == null && r.Places.Count >= men, r.Why ?? r.Places.Count + " for " + men + ", " + r.Places.Count(p => p.Waits) + " wait");
            if (r.Why != null) return;

            Formation f = Made(shape);
            var l = new LineFormation(f, true);
            Set(f, "_arrangement", l);
            var h = new ShapedHeld(f, new ShapedAsk { Men = men }, r, shape, false, At);
            Facing(f, h.Way);
            Check.That(what + ": it stands as long as no other order comes", h.Stands());
            var all = Enumerable.Range(0, men).Select(i => new Man(i)).ToList();
            foreach (Man m in all) l.AddUnit(m);
            ShapedDoors.Clear();
            ShapedDoors.Put(h);
            t.Restart();
            l.FlankWidth = h.Width();
            l.OnFormationFrameChanged(true);
            double laid = t.Elapsed.TotalMilliseconds;
            Stand(what + ", all there", l, h, all, true);
            Console.WriteLine("        " + what + ": worked out in " + planned.ToString("0.0") + " ms (" + g.Asked + " looks at the ground), laid in " + laid.ToString("0.0") + " ms, front " + h.Front + ", files " + l.GetFileCountFromWidth(l.Width) + ", ranks " + l.RankCount);

            // men fall, one by one, from anywhere
            var chance = new Random(7);
            int gone = Math.Min(men - 1, men / 2);
            t.Restart();
            for (int i = 0; i < gone; i++) { Man m = all[chance.Next(all.Count)]; all.Remove(m); l.RemoveUnit(m); }
            if (gone > 0) Console.WriteLine("        " + what + ": " + (t.Elapsed.TotalMilliseconds / gone).ToString("0.000") + " ms for each man who falls");
            Stand(what + ", half of them fallen", l, h, all, men > 2 * h.Front);
            // as many come anew
            for (int i = 0; i < gone; i++) { var m = new Man(10000 + i); all.Add(m); l.AddUnit(m); }
            Stand(what + ", others in their place", l, h, all, true);

            // another order: from the next question on the game's own places count
            h.End();
            Check.That(what + ": after another order it doesn't stand any more", !h.Stands());
            ShapedDoors.Clear();
        }

        /// <summary>Every man has a place of ours, no two the same, and nobody stands behind an empty place at the front while the front could be full.</summary>
        private static void Stand(string what, LineFormation l, ShapedHeld h, List<Man> men, bool full)
        {
            var seen = new HashSet<int>();
            int none = 0, twice = 0, front = 0;
            foreach (Man m in men)
            {
                int i = h.At(m.FormationFileIndex, m.FormationRankIndex);
                if (i < 0) { none++; continue; }
                if (!seen.Add(i)) twice++;
                if (h.Plan.Places[i].Row == 0) front++;
            }
            Check.That(what + ": everybody stands on a place of his own", none == 0 && twice == 0, none + " without, " + twice + " shared");
            if (full) Check.That(what + ": the front is full", front == Math.Min(h.Front, men.Count), front + " of " + h.Front);
        }

        // ---------------------------------------------------------------- a formation with nothing behind it

        private static Formation Made(Shape shape)
        {
            if (!_radius) { Battle(); Radius(); }
            var f = (Formation)FormatterServices.GetUninitializedObject(typeof(Formation));
            Set(f, "_overridenHasAnyMountedUnit", (bool?)false);
            Set(f, "_detachedUnits", new MBList<Agent>());
            Set(f, "_looseDetachedUnits", new MBList<Agent>());
            Set(f, "UnitSpacing", ArrangementOrder.GetUnitSpacingOf(shape));
            object a = FormatterServices.GetUninitializedObject(typeof(ArrangementOrder));
            typeof(ArrangementOrder).GetField("OrderEnum", Any).SetValue(a, shape);
            Set(f, "ArrangementOrder", a);
            object m = FormatterServices.GetUninitializedObject(typeof(MovementOrder));
            typeof(MovementOrder).GetField("OrderEnum", Any).SetValue(m, MovementOrder.MovementOrderEnum.Move);
            Set(f, "_movementOrder", m);
            return f;
        }

        private static readonly ConstructorInfo Place = typeof(WorldPosition).GetConstructor(Any, null, new[] { typeof(UIntPtr), typeof(UIntPtr), typeof(Vec3), typeof(bool) }, null);
        /// <summary>A place of the game's without a field behind it.</summary>
        private static WorldPosition At(ShapedPlace p) => (WorldPosition)Place.Invoke(new object[] { UIntPtr.Zero, UIntPtr.Zero, new Vec3((float)p.X, (float)p.Y, (float)p.Z), true });

        private static bool _radius;
        /// <summary>The game reads how wide a man is from a file of its own; here it is said: 0.38 m to each side.</summary>
        private static void Radius()
        {
            _radius = true;
            var h = new HarmonyLib.Harmony("shaped.bench");
            h.Patch(typeof(Formation).GetMethod(nameof(Formation.GetDefaultUnitDiameter)), new HarmonyLib.HarmonyMethod(typeof(LineChecks).GetMethod(nameof(Wide), Any)));
            // what the game counts anew when somebody comes or falls needs the men themselves
            h.Patch(typeof(Formation).GetMethod(nameof(Formation.OnUnitAddedOrRemoved)), new HarmonyLib.HarmonyMethod(typeof(LineChecks).GetMethod(nameof(Not), Any)));
        }
        private static bool Wide(ref float __result) { __result = 0.76f; return false; }
        private static bool Not() => false;

        /// <summary>An order of the game's asks what time it is in the battle: there is one, and it has just begun.</summary>
        private static void Battle()
        {
            var m = (Mission)FormatterServices.GetUninitializedObject(typeof(Mission));
            GC.SuppressFinalize(m);
            typeof(Mission).GetField("_current", Any).SetValue(null, m);
        }

        private static void Facing(Formation f, Vec2 way) => Set(f, "FacingOrder", FacingOrder.FacingOrderLookAtDirection(way));

        private static void Set(object o, string name, object value)
        {
            for (Type t = o.GetType(); t != null; t = t.BaseType)
            {
                FieldInfo f = t.GetField(name, Any) ?? t.GetField("<" + name + ">k__BackingField", Any);
                if (f != null) { f.SetValue(o, value); return; }
            }
            throw new MissingFieldException(o.GetType().Name, name);
        }
    }
}
