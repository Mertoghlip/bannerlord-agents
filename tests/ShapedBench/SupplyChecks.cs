using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using BannerlordAgents.Battle;
using TaleWorlds.MountAndBlade;
using TaleWorlds.MountAndBlade.Objects.Usables;
using Shape = TaleWorlds.MountAndBlade.ArrangementOrder.ArrangementOrderEnum;

namespace ShapedBench
{
    /// <summary>Ground round a barrel at 0, 0: where one can stand and at what height, and what is solid.</summary>
    internal sealed class Yard : IShapedGround
    {
        /// <summary>The height of the ground there; NaN where there is none.</summary>
        internal Func<double, double, double> Height = (x, y) => 0;
        internal Func<double, double, double, double, bool> Wall = (ax, ay, bx, by) => false;
        public bool Stand(double x, double y, double near, out double z) { z = Height(x, y); return Math.Abs(z - near) <= 1.2; }
        public bool Free(double ax, double ay, double az, double bx, double by, double bz) => !Wall(ax, ay, bx, by);
        public bool Held(double x, double y, double z) => false;
    }

    /// <summary>Stones and arrow barrels (contract battle-shaped, section 8): who sets out, and whether the game still does what that part counts on.</summary>
    internal static class SupplyChecks
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        internal static void All()
        {
            Few();
            Who();
            Near();
            Greedy();
            Beside();
            Stones();
            Foes();
            Setting();
            Game();
            Shield();
        }

        private static SupplyMan Archer(double x, double y = 0, double z = 0, int arrows = 0) => new SupplyMan { X = x, Y = y, Z = z, Bow = true, Arrows = arrows };
        private static SupplyBarrel Barrel(double x, int free = 1) => new SupplyBarrel { X = x, Free = free };
        private static string Told(List<int[]> go) => go.Count == 0 ? "nobody" : string.Join(", ", go.Select(g => g[0] + " to " + g[1]));

        private static List<int[]> Go(IList<SupplyMan> men, IList<SupplyBarrel> barrels, int away = 0, Func<int, int, double> way = null)
            => ShapedSupply.Barrels(men, barrels, away, way ?? ((m, b) => Straight(men[m], barrels[b])));

        private static double Straight(SupplyMan m, SupplyBarrel b) => Math.Sqrt((m.X - b.X) * (m.X - b.X) + (m.Y - b.Y) * (m.Y - b.Y) + (m.Z - b.Z) * (m.Z - b.Z));

        /// <summary>battle-shaped.barrels-few</summary>
        private static void Few()
        {
            List<SupplyMan> Men(int n) => Enumerable.Range(0, n).Select(i => Archer(i * 0.1)).ToList();
            var many = new List<SupplyBarrel> { Barrel(0, 100) };
            Check.That("barrels: of 35 archers without arrows three set out", Go(Men(35), many).Count == 3, Told(Go(Men(35), many)));
            Check.That("barrels: of nine one does, and of a single one he himself", Go(Men(9), many).Count == 1 && Go(Men(1), many).Count == 1);
            Check.That("barrels: whoever is away already counts", Go(Men(35), many, 2).Count == 1 && Go(Men(35), many, 3).Count == 0 && Go(Men(9), many, 1).Count == 0);
            List<SupplyMan> some = Men(12);
            some.AddRange(Enumerable.Range(0, 90).Select(i => new SupplyMan { X = 1 }));
            Check.That("barrels: the tenth is of those with a bow, not of all", Go(some, many).Count == 1);
            some = Men(20);
            foreach (SupplyMan m in some.Take(1)) m.Busy = true;   // he is at a barrel already
            Check.That("barrels: who is away counts among the men: of twenty with one away one more sets out", Go(some, many, 1).Count == 1);
            some = Men(2);
            some.AddRange(Enumerable.Range(0, 30).Select(i => Archer(2, 0, 0, 20)));
            Check.That("barrels: and of all with a bow, also those who still have arrows", Go(some, many).Count == 2);
        }

        /// <summary>battle-shaped.barrels, barrels-enemy</summary>
        private static void Who()
        {
            var one = new List<SupplyBarrel> { Barrel(0) };
            bool Goes(SupplyMan m) => Go(new List<SupplyMan> { m }, one).Count == 1;
            Check.That("barrels: whoever has no arrows left goes", Goes(Archer(5)));
            Check.That("barrels: not with an arrow left, not without a bow, not while he is at something, not with an enemy near him",
                !Goes(Archer(5, 0, 0, 1)) && !Goes(new SupplyMan { X = 5 }) && !Goes(new SupplyMan { X = 5, Bow = true, Busy = true }) && !Goes(new SupplyMan { X = 5, Bow = true, Enemy = true }));
            var men = new List<SupplyMan> { Archer(5) };
            Check.That("barrels: not to one that is taken, and not to one with an enemy near it", Go(men, new List<SupplyBarrel> { Barrel(0, 0) }).Count == 0 && Go(men, new List<SupplyBarrel> { new SupplyBarrel { Free = 1, Enemy = true } }).Count == 0);
            List<SupplyMan> twenty = Enumerable.Range(0, 20).Select(i => Archer(5 + i)).ToList();
            List<int[]> go = Go(twenty, one);
            Check.That("barrels: one man to a free place, the nearest", go.Count == 1 && go[0][0] == 0, Told(go));
            go = Go(twenty, new List<SupplyBarrel> { Barrel(0), Barrel(30) });
            Check.That("barrels: two barrels, two men, each the nearest to his", go.Count == 2 && go.Any(g => g[0] == 0 && g[1] == 0) && go.Any(g => g[0] == 19 && g[1] == 1), Told(go));
            Check.That("barrels: nobody there, nothing goes wrong", Go(new List<SupplyMan>(), one).Count == 0 && Go(men, new List<SupplyBarrel>()).Count == 0);
        }

        /// <summary>battle-shaped.barrels-near: the way on foot counts, and no more ways are asked for than it takes.</summary>
        private static void Near()
        {
            var men = new List<SupplyMan> { Archer(10), Archer(0, 12) };
            var one = new List<SupplyBarrel> { Barrel(0) };
            Check.That("barrels: 40 m on foot are near enough, 41 aren't, and no way at all is none", Go(men, one, 0, (m, b) => 40).Count == 1 && Go(men, one, 0, (m, b) => 41).Count == 0 && Go(men, one, 0, (m, b) => double.NaN).Count == 0);
            List<int[]> go = Go(men, one, 0, (m, b) => m == 0 ? 35 : 13);
            Check.That("barrels: who has the shorter way goes, not who stands nearer as the crow flies", go.Count == 1 && go[0][0] == 1, Told(go));
            int asked = 0;
            List<SupplyMan> many = Enumerable.Range(0, 300).Select(i => Archer(1 + i * 0.1)).ToList();
            var some = Enumerable.Range(0, 10).Select(i => Barrel(i * 3, 1)).ToList();
            go = Go(many, some, 0, (m, b) => { asked++; return Straight(many[m], some[b]); });
            Check.That("barrels: 300 men and ten barrels: few ways are asked for", go.Count == 10 && asked < 60, asked + " ways of " + many.Count * some.Count + ", " + go.Count + " set out");
            asked = 0;
            Go(many, new List<SupplyBarrel> { new SupplyBarrel { X = 0, Y = 60, Free = 1 } }, 0, (m, b) => { asked++; return 1; });
            Check.That("barrels: nobody asks for the way to one that is too far as the crow flies", asked == 0);
        }

        /// <summary>However few ways are asked for, the choice is the one that knowing all of them gives.</summary>
        private static void Greedy()
        {
            var chance = new Random(11);
            int wrong = 0, sent = 0, otherwise = 0;
            double worst = 0;
            for (int n = 0; n < 400; n++)
            {
                var men = Enumerable.Range(0, 1 + chance.Next(120)).Select(i => new SupplyMan { X = chance.Next(90), Y = chance.Next(90), Z = chance.Next(3) * 5, Bow = chance.Next(8) > 0, Arrows = chance.Next(3) == 0 ? 5 : 0, Busy = chance.Next(9) == 0, Enemy = chance.Next(9) == 0 }).ToList();
                var barrels = Enumerable.Range(0, 1 + chance.Next(9)).Select(i => new SupplyBarrel { X = chance.Next(90), Y = chance.Next(90), Z = chance.Next(3) * 5, Free = chance.Next(3), Enemy = chance.Next(9) == 0 }).ToList();
                var ways = new double[men.Count, barrels.Count];
                for (int m = 0; m < men.Count; m++) for (int b = 0; b < barrels.Count; b++) ways[m, b] = chance.Next(6) == 0 ? double.NaN : Straight(men[m], barrels[b]) * (1 + chance.NextDouble());
                int away = chance.Next(3);
                var t = Stopwatch.StartNew();
                List<int[]> go = Go(men, barrels, away, (m, b) => ways[m, b]);
                if (n > 5) worst = Math.Max(worst, t.Elapsed.TotalMilliseconds);
                // in goes of a few ways each, as over several frames: what is known stays known, and the last go gives the same
                var known = new HashSet<int>();
                List<ShapedSupply.Pair> pairs = ShapedSupply.Pairs(men, barrels);
                List<int[]> last = null;
                for (int goes = 0; goes < 400; goes++)
                {
                    int left = 3;
                    bool open = false;
                    last = ShapedSupply.Barrels(men, barrels, away, (m, b) => known.Contains(m * 100 + b) ? ways[m, b] : (open = left-- <= 0) ? double.NaN : known.Add(m * 100 + b) ? ways[m, b] : 0, pairs, () => open);
                    if (!open) break;
                }
                if (Told(last) != Told(go)) otherwise++;
                // the same said plainly: of all pairs that may, always the one with the shortest way
                var plain = new List<int[]>();
                int[] free = barrels.Select(b => b.Free).ToArray();
                int most = Math.Max(1, men.Count(m => m.Bow) / 10) - away;
                while (plain.Count < most)
                {
                    int[] best = null;
                    for (int m = 0; m < men.Count; m++)
                        for (int b = 0; b < barrels.Count; b++)
                        {
                            SupplyMan a = men[m];
                            if (!a.Bow || a.Arrows > 0 || a.Busy || a.Enemy || barrels[b].Enemy || free[b] <= 0 || plain.Any(p => p[0] == m) || !(ways[m, b] <= 40)) continue;
                            if (best == null || ways[m, b] < ways[best[0], best[1]]) best = new[] { m, b };
                        }
                    if (best == null) break;
                    plain.Add(best);
                    free[best[1]]--;
                }
                sent += plain.Count;
                if (Told(go) != Told(plain)) wrong++;
            }
            Check.That("barrels: 400 made-up fields, always the nearest pairs first", wrong == 0 && sent > 400, wrong + " otherwise, " + sent + " set out");
            Check.That("barrels: made in many small goes, the choice is the same", otherwise == 0, otherwise + " otherwise");
            Console.WriteLine("        the slowest choice: " + worst.ToString("0.000") + " ms");
        }

        /// <summary>Beside a barrel: three in four stand where the maps' walking ground is cut out, so nobody could ever get to their middle.</summary>
        private static void Beside()
        {
            double Flat(double[] p) => Math.Sqrt(p[0] * p[0] + p[1] * p[1]);
            List<double[]> Round(Func<double, double, double> height, Func<double, double, double, double, bool> wall = null)
            {
                var y = new Yard { Height = height };
                if (wall != null) y.Wall = wall;
                return ShapedSupply.Spots(0, 0, 0, y);
            }
            double R(double x, double y) => Math.Sqrt(x * x + y * y);
            List<double[]> all = Round((x, y) => 0);
            Check.That("beside a barrel: on open ground a man can come from every side, a metre from its middle", all.Count == 16 && all.All(p => Math.Abs(Flat(p) - 1) < 1e-9), all.Count + " spots");
            List<double[]> cut = Round((x, y) => R(x, y) < 0.75 ? double.NaN : 0);
            Check.That("beside a barrel whose ground is cut out under it there are spots all the same", cut.Count == 16);
            List<double[]> wide = Round((x, y) => R(x, y) < 1.1 ? double.NaN : 0), narrow = Round((x, y) => R(x, y) > 0.9 ? double.NaN : 0);
            Check.That("where a metre is too near or too far, a little more or less is tried", wide.Count == 16 && wide.All(p => Math.Abs(Flat(p) - 1.2) < 1e-9) && narrow.Count == 16 && narrow.All(p => Math.Abs(Flat(p) - 0.8) < 1e-9));
            Check.That("with no ground within reach there is no spot, and nobody is sent", Round((x, y) => R(x, y) < 1.3 ? double.NaN : 0).Count == 0);
            List<double[]> ledge = Round((x, y) => x > 0.3 ? -4 : 0.3 * Math.Sign(-x));
            Check.That("not down on the yard beside a wall's walk, and with the ground's own height", ledge.Count > 0 && ledge.All(p => p[0] <= 0.3 && Math.Abs(p[2]) <= 0.3), ledge.Count + " spots");
            List<double[]> behind = Round((x, y) => 0, (ax, ay, bx, by) => ax > 0.5 != bx > 0.5);
            Check.That("not behind the wall it leans on", behind.Count > 0 && behind.Count < 16 && behind.All(p => p[0] <= 0.5), behind.Count + " spots");

            List<int> asks = ShapedSupply.Asks(all, 10, 0, 0);
            Check.That("he asks for the spot nearest to him first", all[asks[0]][0] > 0.99, asks.Count + " asked");
            bool apart = true;
            for (int i = 0; i < asks.Count; i++) for (int k = 0; k < i; k++) apart &= R(all[asks[i]][0] - all[asks[k]][0], all[asks[i]][1] - all[asks[k]][1]) >= 1.2;
            Check.That("then for others on other sides, three at most", asks.Count == 3 && apart);
            Check.That("a single spot is asked for once, and none not at all", ShapedSupply.Asks(new List<double[]> { new double[] { 1, 0, 0 } }, 5, 5, 0).Count == 1 && ShapedSupply.Asks(new List<double[]>(), 5, 5, 0).Count == 0);

            var spot = new double[] { 1, 0, 0 };
            Check.That("at his spot he reaches into it", ShapedSupply.There(1, 0, 0, spot, 0, 0));
            Check.That("with another man on his spot he reaches into it from close behind or beside him", ShapedSupply.There(1.45, 0, 0, spot, 0, 0) && ShapedSupply.There(1, 0.75, 0, spot, 0, 0));
            Check.That("but not from farther off, from the barrel's other side, or from the floor below", !ShapedSupply.There(1.6, 0, 0, spot, 0, 0) && !ShapedSupply.There(-1, 0, 0, spot, 0, 0) && !ShapedSupply.There(1, 0, -3, spot, 0, 0));
            Check.That("every spot itself is near enough", all.Concat(wide).Concat(narrow).All(p => ShapedSupply.There(p[0], p[1], p[2], p, 0, 0)));
        }

        /// <summary>battle-shaped.stones, stones-near</summary>
        private static void Stones()
        {
            IList<SupplyMan> At(double x, int men, bool busy = false, double z = 0) => Enumerable.Range(0, men).Select(i => new SupplyMan { X = x + i, Z = z, Busy = busy }).ToList();
            int Sends(int places, params IList<SupplyMan>[] f) => ShapedSupply.Stones(f, 0, 0, 0, places);
            Check.That("stones: the formation whose nearest man stands nearest", Sends(2, At(20, 30), At(8, 5), At(12, 50)) == 1);
            Check.That("stones: 25 m are near enough, more isn't", Sends(1, At(25, 5)) == 0 && Sends(1, At(25.1, 5)) == -1);
            Check.That("stones: height counts too", Sends(1, At(20, 5, false, 20)) == -1);
            Check.That("stones: one with fewer free men than places is passed over", Sends(2, At(3, 1), At(9, 2)) == 1 && Sends(2, At(3, 1)) == -1);
            IList<SupplyMan> passes = At(3, 5), partly = At(3, 5);
            foreach (SupplyMan m in passes) m.Leaves = true;
            partly[0].Leaves = true;
            Check.That("stones: who only passes by isn't near; whoever stays there is", Sends(1, passes, At(20, 5)) == 1 && Sends(1, passes) == -1 && Sends(5, partly) == 0);
            Check.That("stones: who is busy doesn't count, neither as the nearest nor as one of enough", Sends(1, At(3, 9, true), At(9, 2)) == 1);
            Check.That("stones: nobody there, or no place to throw from", Sends(1) == -1 && Sends(1, At(3, 0), null) == -1 && Sends(0, At(3, 5)) == -1);
        }

        /// <summary>battle-shaped.barrels-enemy: whether an enemy stands within 15 m, against counting them all.</summary>
        private static void Foes()
        {
            var chance = new Random(5);
            var all = new List<double[]>();
            var f = new SupplyFoes(ShapedSupply.EnemyNear);
            for (int i = 0; i < 60; i++) { var p = new[] { chance.NextDouble() * 400 - 200, chance.NextDouble() * 400 - 200, chance.NextDouble() * 20 }; all.Add(p); f.Add(p[0], p[1], p[2]); }
            int wrong = 0, near = 0;
            for (int i = 0; i < 20000; i++)
            {
                double x = chance.NextDouble() * 460 - 230, y = chance.NextDouble() * 460 - 230, z = chance.NextDouble() * 20;
                bool told = f.Near(x, y, z), is_ = all.Any(p => (p[0] - x) * (p[0] - x) + (p[1] - y) * (p[1] - y) + (p[2] - z) * (p[2] - z) <= 225);
                if (is_) near++;
                if (told != is_) wrong++;
            }
            Check.That("an enemy within 15 m is found, and only then", wrong == 0 && near > 1000, wrong + " wrong of 20000, " + near + " near");
            Check.That("nobody on the field: nobody is near", !new SupplyFoes(15).Near(0, 0, 0));
        }

        /// <summary>battle-shaped.supplies-switch</summary>
        private static void Setting()
        {
            Check.That("battle_supplies is on without a word, and can be switched off", new BattleOptions().Supplies && !BattleOptions.Read(new[] { "battle_supplies = off" }).Supplies && BattleOptions.Read(new[] { "battle_supplies = on" }).Problem == null);
            Check.That("battle_supplies stands in the settings file", new BattleOptions().Written().Contains("\r\nbattle_supplies = on\r\n"));
        }

        // ---------------------------------------------------------------- the installed game

        /// <summary>What the part in the battle takes hold of, and what it counts on in the game's own code: a game that does otherwise shows here and not first in a siege.</summary>
        private static void Game()
        {
            Check.That("the game's barrel and its question about a man's shield are found", BattleSupplies.Install(), BattleSupplies.Fault);
            Check.That("a barrel still has nobody who would send men or let them use it", typeof(ArrowBarrel).GetMethod(nameof(UsableMachine.CreateAIBehaviorObject)).DeclaringType == typeof(UsableMachine));
            Does(typeof(AmmoBarrelBase), "TickAux", "a barrel fills the quivers and lets its man go", "SetWeaponAmountInSlot", "StopUsingGameObject");
            Does(typeof(HumanAIComponent), "RequestMoveToItem", "the game sends a man to a quiver on the ground by the same call", "MoveToUsableGameObject");
            Does(typeof(HumanAIComponent), "MoveToUsableGameObject", "that call notes him there and leads him to it", "OnAIMoveToUse", "SetScriptedPositionAndDirection");
            Does(typeof(UsableMachineAIBase), "OnTick", "at the game's machines a man on his way is led anew by the same call, and uses what he has reached", "SetScriptedPositionAndDirection", "UseGameObject");
            Does(typeof(StandingPoint), "GetPathDistance", "the game asks for the way to a place at a machine by the same question", "GetPathDistanceBetweenPositions");
            Does(typeof(AmmoBarrelBase), nameof(AmmoBarrelBase.OnDeploymentFinished), "a barrel itself unlocks its places when the placing is over", "set_LockUserFrames");
            Does(typeof(StandingPoint), "OnUse", "only at a locked place a man is moved and turned", "get_LockUserFrames", "SetTargetPositionAndDirection");
            Does(typeof(Agent), "StopUsingGameObjectAux", "whoever is let go of is led nowhere any more", "AIMoveToGameObjectDisable", "DisableScriptedMovement");
            Does(typeof(Agent), "OnRemove", "who falls is cleared from what he was at", "StopUsingGameObjectMT");
            Does(typeof(UsableMachine), nameof(UsableMachine.OnMissionEnded), "at the end nobody is left at one", "StopUsingGameObject", "set_IsDeactivated");
            Does(typeof(StonePile), "TickOccasionally", "a pile looks at the same areas and lets its men go itself", "HasAgentsInAttackerSide", "ReleaseAllUserAgentsAndFormations", "StartUsingMachine");
            Does(typeof(SiegeWeapon), "TickAux", "the game puts formations without AI to its engines by the same call", "StartUsingMachine");
            // without a machine behind him: nothing is counted for him anywhere, so nothing can go wrong when he comes back
            var man = (Agent)FormatterServices.GetUninitializedObject(typeof(Agent));
            GC.SuppressFinalize(man);
            var book = (DetachmentManager)FormatterServices.GetUninitializedObject(typeof(DetachmentManager));
            bool quiet = true;
            try { book.AddAgentAsMovingToDetachment(man, null); book.RemoveAgentAsMovingToDetachment(man); } catch (Exception e) { quiet = false; Console.WriteLine(e.Message); }
            Check.That("a man who goes without a detachment isn't in the game's book of detachments", quiet);
        }

        private static void Does(Type t, string method, string what, params string[] calls)
        {
            MethodBase m = t.GetMethod(method, Any | BindingFlags.DeclaredOnly);
            string[] missing = m == null ? calls : calls.Where(c => !Calls(m, c)).ToArray();
            Check.That(what, m != null && missing.Length == 0, m == null ? "no " + t.Name + "." + method : missing.Length == 0 ? null : t.Name + "." + method + " no longer calls " + string.Join(", ", missing));
        }

        private static bool Calls(MethodBase m, string name)
        {
            byte[] il = m.GetMethodBody()?.GetILAsByteArray() ?? new byte[0];
            for (int i = 0; i + 4 < il.Length; i++)
            {
                if (il[i] != 0x28 && il[i] != 0x6F) continue;   // call, callvirt
                try { if (m.Module.ResolveMethod(BitConverter.ToInt32(il, i + 1))?.Name == name) return true; }
                catch { }   // four bytes that only look like a call
            }
            return false;
        }

        /// <summary>In a shield wall a man on his way to a barrel holds no shield up, and everybody else goes on as the game has it.</summary>
        private static void Shield()
        {
            Agent Man() { var a = (Agent)FormatterServices.GetUninitializedObject(typeof(Agent)); GC.SuppressFinalize(a); return a; }
            Agent goes = Man(), stays = Man();
            typeof(Agent).GetField("_creationIndex", Any)?.SetValue(stays, 7);
            FieldInfo bare = typeof(BattleSupplies).GetField("_bare", Any);
            var f = (Formation)FormatterServices.GetUninitializedObject(typeof(Formation));
            GC.SuppressFinalize(f);
            Agent.UsageDirection Held(Agent a) => ArrangementOrder.GetShieldDirectionOfUnit(f, a, Shape.ShieldWall);
            Check.That("in a shield wall the first rank holds its shields up", Held(goes) == Agent.UsageDirection.DefendDown, Held(goes));
            bare.SetValue(null, new HashSet<Agent> { goes });
            Check.That("but not who is on his way to a barrel", Held(goes) == Agent.UsageDirection.None && Held(stays) == Agent.UsageDirection.DefendDown, Held(goes) + ", " + Held(stays));
            bare.SetValue(null, null);
            Check.That("and when he is back he does again", Held(goes) == Agent.UsageDirection.DefendDown);
        }
    }
}
