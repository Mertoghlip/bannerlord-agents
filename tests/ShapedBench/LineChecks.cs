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
            Seats();
            WhoChecks.All();
            FarthestChecks.All();
            MapChecks.All();
            MadeChecks.All();
            Faces();
            Directions();
            OpenChecks.All();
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

        /// <summary>Told to face the enemy: a place counts by how many of them stand where it sees.</summary>
        private static void Faces()
        {
            // one place looks east, one west, each out to 80 m
            ShapedCastle.Station At(int way)
            {
                var s = new ShapedCastle.Station { Fx = Math.Cos(way * Math.PI / 12), Fy = Math.Sin(way * Math.PI / 12) };
                for (int n = -2; n <= 2; n++) for (int b = 0; b < ShapedCastle.Bands; b++) s.Sees.Set((way + n + ShapedCastle.Ways) % ShapedCastle.Ways * ShapedCastle.Bands + b);
                return s;
            }
            ShapedCastle.Station east = At(0), west = At(12);
            var foes = new List<double[]>();
            for (int i = 0; i < 400; i++) foes.Add(new[] { 30 + i % 20, i / 20 - 10.0 });
            var enemy = new ShapedToward(foes, null);
            Check.That("face the enemy: a place that sees them all counts fully, one that looks away not at all", enemy.Counts(east) > 0.95 && enemy.Counts(west) == 0, enemy.Counts(east).ToString("0.00") + " and " + enemy.Counts(west).ToString("0.00"));
            double[] looks = enemy.Looks(east);
            Check.That("face the enemy: he looks at the nearest one he sees, and as his place looks where he sees none", looks != null && looks[0] > 0.9 && enemy.Looks(west) == null);
            var way = new ShapedToward(null, new[] { -1.0, 0 });
            Check.That("face a direction: the places that look there count", way.Counts(west) == 1 && way.Counts(east) == 0);
            Check.That("face the enemy with nobody on the field: nothing counts", new ShapedToward(new List<double[]>(), null).Counts(east) == 0);
        }

        /// <summary>On walls: whoever falls is followed by one man, and nobody else goes elsewhere.</summary>
        private static void Seats()
        {
            var chance = new Random(3);
            var places = new List<ShapedPlace>();
            for (int i = 0; i < 50; i++) places.Add(new ShapedPlace { X = chance.Next(160), Y = 0, Z = 8, View = 0.05 + 0.01 * chance.Next(20), Station = i });
            for (int i = 0; i < 20; i++) places.Add(new ShapedPlace { X = places[i].X, Y = 1, Z = 8, Row = 1 });
            for (int i = 0; i < 30; i++) places.Add(new ShapedPlace { X = 70 + i % 10, Y = 20 + i / 10, Z = 0, Row = 2, Waits = true });
            var men = places.Select(p => new[] { p.X, p.Y, p.Z }).ToList();
            var shoots = men.Select(m => true).ToList();
            var has = Enumerable.Range(0, 100).ToList();
            int Moved(int[] now) => Enumerable.Range(0, now.Length).Count(m => now[m] != has[m]);
            Check.That("on a wall: with nothing changed nobody moves", Moved(ShapedSeats.Keep(places, men, shoots, has)) == 0);
            men.RemoveAt(10); shoots.RemoveAt(10); has.RemoveAt(10);
            int[] after = ShapedSeats.Keep(places, men, shoots, has);
            Check.That("on a wall: one shooter falls, the man behind him takes his place, and one who waits comes up", Moved(after) <= 2 && after.Contains(10), Moved(after) + " moved");
            Check.That("on a wall: no two men on one place", after.Where(p => p >= 0).Distinct().Count() == after.Count(p => p >= 0));
            has = after.ToList();
            for (int m = 0; m < men.Count; m++) if (has[m] >= 0) men[m] = new[] { places[has[m]].X, places[has[m]].Y, places[has[m]].Z };
            Check.That("on a wall: then all is quiet again", Moved(ShapedSeats.Keep(places, men, shoots, has)) == 0);
            shoots[5] = false;
            after = ShapedSeats.Keep(places, men, shoots, has);
            Check.That("on a wall: whoever has nothing left to shoot changes places with one who has", Moved(after) == 2 && !(places[after[5]].Station >= 0), Moved(after) + " moved");
            men.Add(new double[] { 0, 30, 0 }); shoots.Add(true); has.Add(-1);
            after = ShapedSeats.Keep(places, men, shoots, has);
            Check.That("on a wall: a newcomer gets a free place", after[after.Length - 1] >= 0);
            for (int i = 0; i < 40; i++) { men.RemoveAt(0); shoots.RemoveAt(0); has.RemoveAt(0); }
            int most = 0, looks = 0;
            for (; looks < 40; looks++) { after = ShapedSeats.Keep(places, men, shoots, has); int n = Moved(after); most = Math.Max(most, n); if (n == 0) break; has = after.ToList(); }
            Check.That("on a wall: forty fall at once, and the shooting places fill up a few at a time", most <= 8 && has.Count(p => p >= 0 && places[p].Station >= 0) == 50, looks + " looks, " + most + " at most in one");
            // a place on a walk 3 m lower falls free: somebody who waits comes, not the man behind the shooters above it
            var two = new List<ShapedPlace> { new ShapedPlace { X = 0, Y = 0, Z = 10, View = 0.2, Station = 0 }, new ShapedPlace { X = 0, Y = 1, Z = 10, Row = 1 }, new ShapedPlace { X = 0, Y = -4, Z = 7, View = 0.2, Station = 1 }, new ShapedPlace { X = 5, Y = 30, Z = 0, Row = 2, Waits = true } };
            int[] low = ShapedSeats.Keep(two, new List<double[]> { new[] { 0.0, 0, 10 }, new[] { 0.0, 1, 10 }, new[] { 5.0, 30, 0 } }, new[] { true, true, true }, new[] { 0, 1, 3 });
            Check.That("on a wall: to a free place on another walk comes one who waits", low[1] == 1 && low[2] == 2, string.Join(" ", low));
            // the same wall with more places, numbered otherwise: everybody keeps his
            var more = places.Select(p => new ShapedPlace { X = p.X, Y = p.Y, Z = p.Z, View = p.View, Station = p.Station, Row = p.Row, Waits = p.Waits }).Reverse().ToList();
            for (int i = 0; i < 10; i++) more.Insert(i * 3, new ShapedPlace { X = 200 + i, Y = 0, Z = 8, View = 0.2, Station = 100 + i });
            int[] carried = ShapedSeats.Carry(places, more, has);
            Check.That("on a wall: laid anew for more men, whoever has a place keeps it", Enumerable.Range(0, has.Count).All(m => has[m] < 0 || carried[m] >= 0 && Math.Abs(more[carried[m]].X - places[has[m]].X) < 1 && more[carried[m]].Station == places[has[m]].Station), carried.Count(p => p >= 0) + " of " + has.Count(p => p >= 0));
            var t = Stopwatch.StartNew();
            for (int i = 0; i < 100; i++) ShapedSeats.Keep(places, men, shoots, has);
            Console.WriteLine("        a look at " + men.Count + " men on a wall: " + (t.Elapsed.TotalMilliseconds / 100).ToString("0.000") + " ms");
        }

        /// <summary>The direction without an angle is the one the angle gives, all round and at any distance.</summary>
        private static void Directions()
        {
            var chance = new Random(11);
            int wrong = 0;
            for (int i = 0; i < 200000; i++)
            {
                double a = chance.NextDouble() * 2 * Math.PI, d = 1 + chance.NextDouble() * 200, x = Math.Cos(a) * d, y = Math.Sin(a) * d, exact = a / (2 * Math.PI) * 24;
                if (Math.Abs(exact - Math.Floor(exact) - 0.5) < 1e-6) continue;      // right between two of them either will do
                if (ShapedToward.Direction(x, y) != (int)Math.Round(exact) % 24) wrong++;
            }
            Check.That("which of the 24 directions somebody stands in, 200,000 times", wrong == 0, wrong + " wrong");
            Check.That("straight ahead, left, back and right", ShapedToward.Direction(5, 0) == 0 && ShapedToward.Direction(0, 5) == 6 && ShapedToward.Direction(-5, 0) == 12 && ShapedToward.Direction(0, -5) == 18);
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
