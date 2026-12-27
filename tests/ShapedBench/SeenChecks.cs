using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using BannerlordAgents.Battle;
using HarmonyLib;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using Shape = TaleWorlds.MountAndBlade.ArrangementOrder.ArrangementOrderEnum;

namespace ShapedBench
{
    /// <summary>
    /// Scattered archers told to face the enemy: whether a place sees him is told by the line from there to him, not by what it sees in steps of 15 degrees (battle-shaped.face-anew). And nobody is
    /// sent to a place whose ground is gone since the castle was looked through. On a made-up castle, four walls with teeth; private things by their names, so that it runs on older code too.
    /// </summary>
    internal static class SeenChecks
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        internal static void All()
        {
            _c = MadeCastle.Square(6);
            Say("who sees the enemy", Lines);
            Say("a line at a time", InTurns);
            Say("ground that is gone", Gone);
            MadeBattle.Ready();
            var h = new Harmony("seen.bench");
            h.Patch(typeof(ShapedScene).GetMethod("Stand", Any), new HarmonyMethod(typeof(SeenChecks).GetMethod(nameof(Ground), Any)));
            h.Patch(typeof(ShapedScene).GetMethod("Free", Any), new HarmonyMethod(typeof(SeenChecks).GetMethod(nameof(Line), Any)));
            try
            {
                Say("in a battle", InBattle);
                Say("a wall shot down", ShotDown);
            }
            finally { h.UnpatchAll("seen.bench"); MadeBattle.Over(); }
        }

        private static void Say(string what, Action check)
        {
            _down = null;
            try { check(); }
            catch (Exception e) { Check.That(what + ": runs to its end", false, OrderChecks.Told(e is TargetInvocationException && e.InnerException != null ? e.InnerException : e)); }
        }

        private static MadeCastle _c;
        /// <summary>The castle again, where every question is counted, and some ground is gone.</summary>
        private sealed class Asked : IShapedGround
        {
            internal int Lines, Stands;
            internal Func<double, double, bool> Down;
            public bool Stand(double x, double y, double near, out double z) { Stands++; return _c.Stand(x, y, near, out z) && !(Down != null && Down(x, y)); }
            public bool Held(double x, double y, double z) => false;
            public bool Free(double ax, double ay, double az, double bx, double by, double bz) { Lines++; return _c.Free(ax, ay, az, bx, by, bz); }
        }

        private static bool Sees(double x, double y, double z, double[] f)
        {
            double d = Math.Sqrt((f[0] - x) * (f[0] - x) + (f[1] - y) * (f[1] - y));
            return d >= 7.5 && d <= 120 && _c.Free(x, y, z + ShapedCastle.Eye, f[0], f[1], f[2] + ShapedCastle.Breast);
        }

        /// <summary>
        /// How many of these men see none of the enemies although another place had to be given before theirs. The enemy counts as much as the view (battle-shaped.face-anew): a place is worth the share of the
        /// enemies it has a free line to, less what a man there takes from the view of those beside him, and up to 8 in 100 for the way; a man who sees nobody is worth the view he adds. told: one such case.
        /// </summary>
        private static int Passed(List<ShapedPlace> held, List<double[]> foes, out string told)
        {
            told = "";
            double best = 0.02;                        // less than that brings nothing
            ShapedCastle.Station at = null;
            foreach (ShapedCastle.Station s in _c.Castle.Stations)
            {
                if (s.Inside || s.Slit || (s.X - 18) * (s.X - 18) + s.Y * s.Y >= 400 || held.Any(p => (p.X - s.X) * (p.X - s.X) + (p.Y - s.Y) * (p.Y - s.Y) < 0.49)) continue;
                int seen = foes.Count(f =>
                {
                    int aside = (ShapedToward.Direction(f[0] - s.X, f[1] - s.Y) - s.Out + 24) % 24;       // farther aside than 75 degrees nobody looks from there
                    return (aside <= 5 || aside >= 19) && Sees(s.X, s.Y, s.Z, f);
                });
                if (seen == 0) continue;
                double worth = seen / (double)foes.Count - 0.08;
                foreach (ShapedPlace p in held)
                {
                    if ((p.X - s.X) * (p.X - s.X) + (p.Y - s.Y) * (p.Y - s.Y) > 9) continue;
                    ShapedCastle.Station his = _c.Castle.Stations[p.Station];
                    worth -= ShapedCastle.Hides(his, s.X, s.Y, s.Z).Both(his.Sees).Count / (double)his.Field;
                }
                if (worth <= best) continue;
                best = worth;
                at = s;
            }
            if (at == null) return 0;
            List<ShapedPlace> blind = held.Where(p => p.View < best - 1e-6 && !foes.Any(f => Sees(p.X, p.Y, p.Z, f))).ToList();
            if (blind.Count > 0) told = blind.Count + " see nobody, one at " + blind[0].X.ToString("0.0") + " " + blind[0].Y.ToString("0.0") + " who adds " + blind[0].View.ToString("0.00") + ", and the place at " + at.X.ToString("0.0") + " " + at.Y.ToString("0.0") + " is worth " + best.ToString("0.00");
            return blind.Count;
        }

        /// <summary>Twelve archers over the east wall, round its middle.</summary>
        private static ShapedResult Plan(IShapedGround g, ShapedToward toward) => ShapedScatter.Plan(18, 0, 6, 12, 12, 80, g, _c.Castle, null, toward);

        // ---------------------------------------------------------------- the line to him

        private static void Lines()
        {
            var chance = new Random(7);
            int blind = 0, all = 0, seen = 0, looks = 0, spots = 0;
            string worst = "";
            for (int n = 0; n < 60; n++)
            {
                // the whole enemy at one spot before the wall: whoever sees it sees him
                var foe = new[] { 32 + chance.NextDouble() * 60, chance.NextDouble() * 80 - 40, 0 };
                ShapedResult r = Plan(_c, new ShapedToward(new List<double[]> { foe }, null));
                List<ShapedPlace> see = r.Places.Where(p => Sees(p.X, p.Y, p.Z, foe)).ToList();
                int wrong = Passed(r.Places, new List<double[]> { foe }, out string told);
                spots++;
                seen += see.Count;
                all += r.Places.Count;
                blind += wrong;
                if (wrong > 0 && worst == "") worst = "; he at " + foe[0].ToString("0") + " " + foe[1].ToString("0") + ": " + told;
                foreach (ShapedPlace p in see)
                {
                    double dx = foe[0] - p.X, dy = foe[1] - p.Y;
                    if ((p.Fx * dx + p.Fy * dy) / Math.Sqrt(dx * dx + dy * dy) < 0.99) looks++;
                }
            }
            Check.That("told to face the enemy, he at one of " + spots + " spots: nobody stands where he doesn't see him while a place with a free line to him, worth more, is empty", blind == 0 && seen > all / 2, blind + " men, " + seen + " of " + all + " see him" + worst);
            Check.That("and whoever sees him looks at him", looks == 0, looks + " of " + seen + " look elsewhere");
        }

        /// <summary>As the battle asks: only so many lines in each turn. On older code there is no such way.</summary>
        private static void InTurns()
        {
            MethodInfo plan = typeof(ShapedScatter).GetMethod("Plan", Any);
            List<double[]> foes = Enumerable.Range(0, 300).Select(i => new[] { 45 + i % 20 * 1.5, i / 20 * 1.5 - 10, 0 }).ToList();
            var toward = new ShapedToward(foes, null);
            var g = new Asked();
            ShapedResult whole = Plan(g, toward);
            int all = g.Lines, places = _c.Castle.Stations.Count(s => !s.Inside);
            Check.That("told to face 300 enemies: lines are asked for, but not from every place to every one of them", all > 0 && all < places * 50 / 2, all + " lines, " + places + " places");
            g.Lines = 0;
            ShapedResult again = Plan(g, toward);
            Check.That("what is known isn't asked again", g.Lines == 0 && Same(whole, again), g.Lines + " lines");
            if (plan.GetParameters().Length < 11) { Check.That("the lines are asked for over several turns", false, "there is no such way"); return; }
            toward = new ShapedToward(foes, null);
            int turns = 0, most = 0;
            ShapedResult r;
            do
            {
                int before = g.Lines;
                r = (ShapedResult)plan.Invoke(null, new object[] { 18.0, 0.0, 6.0, 12, 12, 80.0, g, _c.Castle, null, toward, (Func<bool>)(() => g.Lines - before < 40) });
                most = Math.Max(most, g.Lines - before);
                turns++;
            } while (r.Places.Count == 0 && turns < 1000);
            Check.That("forty lines in each turn: in the end the same places as at once, and no line twice", Same(whole, r) && most <= 40 && turns > 1 && g.Lines == all, turns + " turns, " + g.Lines + " lines");
        }

        private static bool Same(ShapedResult a, ShapedResult b) => a.Places.Count > 0 && a.Places.Select(p => p.Station).SequenceEqual(b.Places.Select(p => p.Station));

        // ---------------------------------------------------------------- ground that is gone

        private static void Gone()
        {
            var g = new Asked();
            List<ShapedPlace> before = Plan(g, null).Places;
            // the wall is shot down where the first two of them would stand
            g.Down = (x, y) => before.Take(2).Any(p => Math.Abs(p.X - x) < 1.5 && Math.Abs(p.Y - y) < 1.5);
            g.Stands = 0;
            List<ShapedPlace> after = Plan(g, null).Places;
            Check.That("a piece of wall is gone since the castle was looked through: nobody is sent there, and everybody has a place", before.Count == 12 && after.Count == 12 && !after.Any(p => g.Down(p.X, p.Y)), after.Count(p => g.Down(p.X, p.Y)) + " sent there, " + after.Count + " places");
            Check.That("and the ground is asked once for each place that is given or gone", g.Stands >= 12 && g.Stands <= 24, g.Stands + " times");
        }

        // ---------------------------------------------------------------- in a made-up battle

        private static Func<double, double, bool> _down;
        private static int _lines;
        private static bool Ground(double __0, double __1, double __2, ref double __3, ref bool __result)
        {
            __result = _c.Stand(__0, __1, __2, out __3) && !(_down != null && _down(__0, __1));
            return false;
        }
        /// <summary>A line takes 0.05 ms here, three times as long as in the game.</summary>
        private static bool Line(double __0, double __1, double __2, double __3, double __4, double __5, ref bool __result)
        {
            _lines++;
            var t = Stopwatch.StartNew();
            __result = _c.Free(__0, __1, __2, __3, __4, __5);
            while (t.Elapsed.TotalMilliseconds < 0.05) { }
            return false;
        }

        /// <summary>Twenty archers scattered over the east wall, or at our places there by hand.</summary>
        private static MadeBattle OnTheWall(out Formation f)
        {
            var b = new MadeBattle();
            MadeBattle.High = (x, y) => Math.Max(Math.Abs(x), Math.Abs(y)) > 16 && Math.Max(Math.Abs(x), Math.Abs(y)) < 19.6 ? 6 : 0;
            Set(b.Shaped, "_castle", _c.Castle);
            f = b.Of(5);
            List<Agent> men = Units(f);
            for (int i = 0; i < men.Count; i++) Stand(men[i], 17 + i % 2, i / 2 - 5, 6);
            return b;
        }

        private static void InBattle()
        {
            MadeBattle b = OnTheWall(out Formation f);
            List<Agent> foes = b.Mission.DefenderTeam.ActiveAgents.ToList();
            for (int i = 0; i < foes.Count; i++) Stand(foes[i], 48 + i % 6, 9 + i / 6, 0);
            f.SetArrangementOrder(ArrangementOrder.ArrangementOrderScatter);
            f.SetMovementOrder(MovementOrder.MovementOrderMove(new WorldPosition(b.Mission.Scene, UIntPtr.Zero, new Vec3(18, 0, 6), false)));
            _lines = 0;
            b.Shaped.Faces(f, null, true);
            int most = 0, frames = 0;
            while (frames < 400 && !(ShapedDoors.Of(f) is ShapedHeld got && got.Scatter))
            {
                int before = _lines;
                Set(b.Mission, "_cachedMissionTime", b.Mission.CurrentTime + 0.02f);
                b.Shaped.OnMissionTick(0.02f);
                most = Math.Max(most, _lines - before);
                frames++;
            }
            ShapedHeld h = ShapedDoors.Of(f);
            Check.That("in a battle: told to face the enemy, scattered archers get their places", h != null && h.Scatter && h.Plan.Places.Count >= 15, h == null ? b.Broken() ?? "none in " + frames + " frames" : h.Plan.Places.Count + " places after " + frames + " frames, " + _lines + " lines");
            // 2 ms are 40 lines of 0.05 ms
            Check.That("and the lines to him are asked for a few in each frame", _lines > 0 && most <= 45, most + " in one frame");
            if (h == null) return;
            List<double[]> at = foes.Select(a => new double[] { a.Position.x, a.Position.y, a.Position.z }).ToList();
            int see = h.Plan.Places.Count(p => at.Any(q => Sees(p.X, p.Y, p.Z, q))), wrong = Passed(h.Plan.Places, at, out string told);
            Check.That("three in four of them at least see one of the enemies, and nobody else is passed over for a place that does", 4 * see >= 3 * h.Plan.Places.Count && wrong == 0, see + " of " + h.Plan.Places.Count + (wrong > 0 ? "; " + told : ""));
        }

        /// <summary>Fifteen shooting places for twenty archers: who has none takes the place of one who falls, but for one whose wall is gone.</summary>
        private static void ShotDown()
        {
            MadeBattle b = OnTheWall(out Formation f);
            List<ShapedCastle.Station> st = _c.Castle.Stations.Where(s => !s.Inside && s.X > 16 && Math.Abs(s.Y) < 14).OrderBy(s => s.Y).ToList();
            List<ShapedPlace> places = Enumerable.Range(0, 15).Select(i => st[i * (st.Count - 1) / 14]).Select(s => new ShapedPlace { X = s.X, Y = s.Y, Z = s.Z, Fx = 1, View = 0.1, Along = s.Y, Floor = s.Floor, Station = s.Number }).ToList();
            var ask = new ShapedAsk { Men = 20, Shooters = 20, Across = 1.52, Deep = 1.56, Line = new List<double[]> { new double[] { 18, -14, 6 }, new double[] { 18, 14, 6 } }, Look = new double[] { 1, 0 } };
            MethodInfo give = typeof(BattleShaped).GetMethod("Give", Any);
            var parts = new List<ShapedPart> { new ShapedPart { F = f, Ask = ask, Plan = new ShapedResult { Places = places, CanShoot = 15 } } };
            give.Invoke(b.Shaped, give.GetParameters().Length == 3 ? new object[] { parts, Shape.Line, false } : new object[] { parts, Shape.Line });
            ShapedHeld h = BattleShaped.On(f);
            foreach (Agent a in Units(f)) { int i = h.At(a); if (i >= 0) Stand(a, places[i].X, places[i].Y, places[i].Z); }
            string Falls(int place)
            {
                Agent a = Units(f).First(m => h.At(m) == place);
                a.Formation = null;
                Marshal.WriteInt32(new IntPtr((long)((UIntPtr)Get(a, "_statePointer")).ToUInt64()), (int)AgentState.Killed);
                for (int i = 0; i < 4; i++)
                {
                    Set(b.Mission, "_cachedMissionTime", b.Mission.CurrentTime + 1);
                    b.Shaped.OnMissionTick(1);
                }
                return !ReferenceEquals(BattleShaped.On(f), h) ? "the line is another one" : Units(f).Any(m => h.At(m) == place) ? "taken" : "free";
            }
            string stands = Falls(4);
            _down = (x, y) => Math.Abs(y - places[9].Y) < 0.5 && Math.Abs(x - places[9].X) < 2;
            string gone = Falls(9);
            Check.That("one falls, and somebody comes to his place", stands == "taken", stands);
            Check.That("one falls with the wall under him: nobody is sent there any more", gone == "free", gone);
            Check.That("and all the others stand at places of their own", Units(f).Count(m => h.At(m) >= 0) == 14 && Units(f).Where(m => h.At(m) >= 0).Select(m => h.At(m)).Distinct().Count() == 14, Units(f).Count(m => h.At(m) >= 0) + " of 14");
        }

        // ---------------------------------------------------------------- by name

        private static List<Agent> Units(Formation f) => f.GetUnitsWithoutDetachedOnes().ToList();
        private static void Stand(Agent a, double x, double y, double z) => Marshal.StructureToPtr(new Vec3((float)x, (float)y, (float)z), new IntPtr((long)((UIntPtr)Get(a, "_positionPointer")).ToUInt64()), false);

        private static FieldInfo Field(object o, string name)
        {
            for (Type t = o.GetType(); t != null; t = t.BaseType) if ((t.GetField(name, Any) ?? t.GetField("<" + name + ">k__BackingField", Any)) is FieldInfo f) return f;
            throw new MissingFieldException(o.GetType().Name, name);
        }
        private static void Set(object o, string name, object value) => Field(o, name).SetValue(o, value);
        private static object Get(object o, string name) => Field(o, name).GetValue(o);
    }
}
