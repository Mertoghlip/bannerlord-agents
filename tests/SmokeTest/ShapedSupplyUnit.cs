using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Reflection;
using BannerlordAgents.Battle;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// Stones and arrow barrels, without the game (ontology/contracts/battle-shaped.md, sections 8 and 9): who sets out to which barrel (ShapedSupply.Barrels), which formation throws from a stone pile
        /// (ShapedSupply.Stones), and their switch in battle.txt. Written from the entries and the contract alone, on crowds made up here; each check begins with the id of its entry or with the contract's section.
        /// </summary>
        private static void ShapedSupplyUnitTests(string root)
        {
            CultureInfo was = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("de-DE");
                new SupplyBarrelsBench().Run();
                new SupplyStonesBench().Run();
                new SupplySwitchBench().Run();
            }
            finally { CultureInfo.CurrentCulture = was; }
        }

        // ---------- what the three share ----------

        private static class SupplyMade
        {
            // the three questions these checks ask, each in one place, where a wrong stand-in can answer too, to see whether they notice
            internal static Func<IList<SupplyMan>, IList<SupplyBarrel>, int, Func<int, int, double>, List<int[]>> AskBarrels = (men, barrels, away, way) => ShapedSupply.Barrels(men, barrels, away, way);
            internal static Func<IList<IList<SupplyMan>>, double, double, double, int, int> AskStones = (formations, x, y, z, places) => ShapedSupply.Stones(formations, x, y, z, places);
            internal static Func<string[], SupplyFile> AskFile = lines => SupplyFile.Of(BattleOptions.Read(lines));
            internal static Func<SupplyFile> AskNew = () => SupplyFile.Of(new BattleOptions());

            internal static int Crowds = 800;                  // how many by chance; fewer while I only try wrong answers
            internal static string N(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
            internal static string Wrong(List<string> wrong) => wrong.Count == 0 ? "all right" : string.Join(" | ", wrong.Take(3)) + (wrong.Count > 3 ? " | and " + (wrong.Count - 3) + " more" : "");
            internal static double Far(SupplyMan m, double x, double y, double z) => Math.Sqrt((m.X - x) * (m.X - x) + (m.Y - y) * (m.Y - y) + (m.Z - z) * (m.Z - z));
            internal static string Look(SupplyMan m) => N(m.X) + "," + N(m.Y) + "," + N(m.Z) + (m.Bow ? " bow" : "") + " " + m.Arrows + (m.Busy ? " busy" : "") + (m.Enemy ? " enemy" : "");
            internal static string Look(SupplyBarrel b) => N(b.X) + "," + N(b.Y) + "," + N(b.Z) + " free " + b.Free + (b.Enemy ? " enemy" : "");
            internal static void Part(string what, Action part)
            {
                try { part(); }
                catch (Exception e) { Check(false, "contract 8, " + what + ": nothing here throws, but " + part.Method.Name + " ended with " + e.GetType().Name + ": " + e.Message + " " + (e.StackTrace ?? "").Split('\n').FirstOrDefault()?.Trim()); }
            }
            internal static List<T> Mixed<T>(IEnumerable<T> all, Random dice) => all.Select(a => (a, dice.Next())).OrderBy(a => a.Item2).Select(a => a.a).ToList();
        }

        // ---------- barrels ----------

        /// <summary>A formation and the barrels near it. The way on foot is the straight one unless I say another; it is never shorter than the straight one, so that who looks at that first is right too.</summary>
        private sealed class SupplyYard
        {
            // no constants, so that I can try wrong ones
            internal static double Near = 40;
            internal static int OneIn = 10, Least = 1;
            // what I call ordinary, few men and few barrels: no more barrels than this near one man, and no more ways than this in all. Here a limit to the ways asked for may cost nobody his barrel.
            private const int FewBarrels = 4, FewWays = 32;

            public List<SupplyMan> Men = new List<SupplyMan>();
            public List<SupplyBarrel> Barrels = new List<SupplyBarrel>();
            public int Away;                                    // those away are in the list too, busy
            public int Asked;                                   // how many ways on foot were asked for
            public readonly HashSet<(int, int)> Known = new HashSet<(int, int)>();   // and which
            public string Odd;                                  // a way asked for that can't be meant
            private readonly Dictionary<(SupplyMan, SupplyBarrel), double> _foot = new Dictionary<(SupplyMan, SupplyBarrel), double>();

            public SupplyYard Man(double x, double y = 0, bool bow = true, int arrows = 0, bool busy = false, bool enemy = false, double z = 0) { Men.Add(new SupplyMan { X = x, Y = y, Z = z, Bow = bow, Arrows = arrows, Busy = busy, Enemy = enemy }); return this; }
            /// <summary>So many more archers with arrows in their quivers: of twenty two may be away.</summary>
            public SupplyYard Archers(int many, int arrows = 20) { for (int i = 0; i < many; i++) Man(i % 10, 3 + i / 10, arrows: arrows); return this; }
            /// <summary>So many who are at a barrel or on their way already.</summary>
            public SupplyYard Gone(int many) { for (int i = 0; i < many; i++) Man(4 + i % 10, -5 - i / 10, busy: true); Away += many; return this; }
            public SupplyYard Foot(int many) { for (int i = 0; i < many; i++) Man(i % 10, 3 + i / 10, bow: false); return this; }
            public SupplyYard Barrel(double x, double y = 0, int free = 1, bool enemy = false, double z = 0) { Barrels.Add(new SupplyBarrel { X = x, Y = y, Z = z, Free = free, Enemy = enemy }); return this; }
            public double Straight(int m, int b) => SupplyMade.Far(Men[m], Barrels[b].X, Barrels[b].Y, Barrels[b].Z);
            public SupplyYard Way(int m, int b, double metres)
            {
                if (metres < Straight(m, b) - 1e-9) throw new InvalidOperationException("my own mistake: a way on foot shorter than the straight one");
                _foot[(Men[m], Barrels[b])] = metres;
                return this;
            }
            public double Of(int m, int b) => _foot.TryGetValue((Men[m], Barrels[b]), out double way) ? way : Straight(m, b);
            public double OnFoot(int m, int b)
            {
                Asked++;
                if (m >= 0 && m < Men.Count && b >= 0 && b < Barrels.Count) { Known.Add((m, b)); return Of(m, b); }
                Odd = "man " + m + " of " + Men.Count + " to barrel " + b + " of " + Barrels.Count;
                return double.NaN;
            }
            /// <summary>The same men and barrels in another order, with the same ways between them.</summary>
            public SupplyYard InOrder(List<SupplyMan> men, List<SupplyBarrel> barrels)
            {
                var y = new SupplyYard { Men = men, Barrels = barrels, Away = Away };
                foreach (var f in _foot) y._foot[f.Key] = f.Value;
                return y;
            }

            public int Bows => Men.Count(m => m.Bow);
            public int May => Math.Max(0, Math.Max(Least, Bows / OneIn) - Away);
            public bool Goes(int m) => Men[m].Bow && Men[m].Arrows == 0 && !Men[m].Busy && !Men[m].Enemy;
            public bool Serves(int b) => Barrels[b].Free > 0 && !Barrels[b].Enemy;
            public bool Reaches(int m, int b) => Of(m, b) <= Near;   // no way at all, NaN, is never that
            public bool Ordinary
            {
                get
                {
                    int[] near = Enumerable.Range(0, Men.Count).Where(Goes).Select(m => Enumerable.Range(0, Barrels.Count).Count(b => Serves(b) && Straight(m, b) <= Near)).ToArray();
                    return near.All(n => n <= FewBarrels) && near.Sum() <= FewWays;
                }
            }
            public string Look() => string.Join("; ", Men.Select(SupplyMade.Look)) + " || " + string.Join("; ", Barrels.Select(SupplyMade.Look));
        }

        private sealed class SupplyBarrelsBench
        {
            private const string Who = "battle-shaped.barrels", Enemy = "battle-shaped.barrels-enemy", Near = "battle-shaped.barrels-near", Few = "battle-shaped.barrels-few", Pairs = "contract 8, Barrels";
            private readonly List<string> _twice = new List<string>(), _touched = new List<string>(), _odd = new List<string>();
            private int _questions;

            public void Run()
            {
                foreach (Action part in new Action[] { WhoMayGo, OneAmongAll, WhichBarrel, HowFar, OnFootNotStraight, NoWay, NearestFirst, NoneForTwo, OneInTen, WhoCounts, HowManyAway, NoneAtAll, AllAlike, ByChance, OtherOrder, OneMoreAway, AtAnyPlace, FewWays, TheSameAgain }) SupplyMade.Part("Barrels", part);
            }

            // ---------- asking ----------

            private static string Text(List<int[]> pairs) => pairs == null ? "null" : pairs.Count == 0 ? "nobody" : string.Join(" ", pairs.OrderBy(p => p == null || p.Length == 0 ? -1 : p[0]).Select(p => p == null ? "null" : string.Join(">", p)));

            /// <summary>Asks twice, and remembers when the second answer is another one or when a man or a barrel was changed by the question.</summary>
            private List<int[]> Ask(SupplyYard y)
            {
                _questions++;
                string before = y.Look();
                y.Asked = 0;
                y.Known.Clear();
                List<int[]> got = SupplyMade.AskBarrels(y.Men, y.Barrels, y.Away, y.OnFoot);
                string first = Text(got);
                if (y.Look() != before) _touched.Add(before + " -> " + y.Look());
                string again = Text(SupplyMade.AskBarrels(y.Men, y.Barrels, y.Away, y.OnFoot));
                if (first != again) _twice.Add(first + ", then " + again);
                if (y.Odd != null) _odd.Add(y.Odd);
                return got;
            }
            /// <summary>What is wrong with an answer by any of the rules; nothing: "".</summary>
            private static string Faults(SupplyYard y, List<int[]> got) => Shape(y, got) ?? string.Join(", ", Rules.Select(k => k.Look(y, got)).Where(f => f != null));
            /// <summary>Exactly these set out, each to this barrel, "man>barrel".</summary>
            private void Is(string id, string what, SupplyYard y, string expected)
            {
                string got = Text(Ask(y));
                Check(got == expected, id + ": " + what + " (sent: " + got + (got == expected ? "" : ", not " + expected) + ")");
            }
            private void Many(string id, string what, SupplyYard y, int expected)
            {
                List<int[]> got = Ask(y);
                Check(got != null && got.Count == expected, id + ": " + what + " (sent: " + (got == null ? "null" : got.Count.ToString()) + (got?.Count == expected ? "" : ", not " + expected) + ")");
            }

            // ---------- who may go ----------

            private void WhoMayGo()
            {
                foreach (bool bow in new[] { true, false })
                    foreach (int arrows in new[] { 0, 1 })
                        foreach (bool busy in new[] { false, true })
                            foreach (bool enemy in new[] { false, true })
                            {
                                bool goes = bow && arrows == 0 && !busy && !enemy;
                                Is(enemy && bow && arrows == 0 && !busy ? Enemy : Who, "a man " + (bow ? "with" : "without") + " a bow, " + (arrows == 0 ? "no arrow left" : "one arrow left") + (busy ? ", busy" : "") + (enemy ? ", an enemy near him" : "") + ", 5 m from a barrel: " + (goes ? "he goes" : "he stays"),
                                    new SupplyYard().Man(0, bow: bow, arrows: arrows, busy: busy, enemy: enemy).Barrel(5), goes ? "0>0" : "nobody");
                            }
                foreach (int arrows in new[] { 2, 12, 60 }) Is(Who, "an archer with " + arrows + " arrows stays, the barrel right beside him", new SupplyYard().Man(0, arrows: arrows).Barrel(0.5), "nobody");
            }

            /// <summary>All sixteen kinds of men at once; the only one who may go stands farthest from the barrel.</summary>
            private void OneAmongAll()
            {
                foreach (int at in new[] { 0, 7, 15 })
                {
                    var y = new SupplyYard();
                    var kinds = Enumerable.Range(0, 16).Where(k => k != 0).ToList();
                    kinds.Insert(at, 0);
                    for (int i = 0; i < 16; i++) { int k = kinds[i]; y.Man(k == 0 ? 0 : 20 + k % 5, k == 0 ? 0 : k / 5, bow: (k & 1) == 0, arrows: (k & 2) == 0 ? 0 : 9, busy: (k & 4) != 0, enemy: (k & 8) != 0); }
                    y.Archers(20).Barrel(30, free: 4);
                    Is(Who, "all fifteen kinds of men who may not go stand nearer to the barrel than the one who may, number " + at + " of the list: he goes alone", y, at + ">0");
                }
            }

            // ---------- which barrel ----------

            private void WhichBarrel()
            {
                foreach (int free in new[] { 0, 1, 3 })
                    foreach (bool enemy in new[] { false, true })
                    {
                        bool good = free > 0 && !enemy;
                        Is(enemy && free > 0 ? Enemy : Who, "a barrel with " + (free == 0 ? "no free place" : free + " free") + (enemy ? ", an enemy near it" : "") + ": " + (good ? "he goes" : "he stays"), new SupplyYard().Man(0).Barrel(5, free: free, enemy: enemy), good ? "0>0" : "nobody");
                    }
                Is(Enemy, "an enemy stands at the nearest barrel, none at the next: he goes to the next", new SupplyYard().Man(0).Barrel(5, enemy: true).Barrel(12), "0>1");
                Is(Who, "nobody finds a place at the nearest barrel any more: he goes to the next", new SupplyYard().Man(0).Barrel(5, free: 0).Barrel(12), "0>1");
                Is(Enemy, "an enemy near him, none near his comrade farther off: the comrade goes", new SupplyYard().Man(0, enemy: true).Man(-20).Barrel(5), "1>0");
                Is(Who, "five barrels round one man: he goes to one of them, the nearest, once", new SupplyYard().Man(0).Barrel(9).Barrel(-7).Barrel(0, 4).Barrel(0, -6).Barrel(20), "0>2");
            }

            private void HowFar()
            {
                double limit = SupplyYard.Near;
                foreach (double way in new[] { 0, 0.4, 5, limit - 0.01, limit }) Is(Near, SupplyMade.N(way) + " m on foot, " + SupplyMade.N(limit) + " are allowed: he goes", new SupplyYard().Man(0).Barrel(0).Way(0, 0, way), "0>0");
                foreach (double way in new[] { limit + 0.01, limit + 1, 100, 5000 }) Is(Near, SupplyMade.N(way) + " m on foot, more than the " + SupplyMade.N(limit) + " allowed: he stays", new SupplyYard().Man(0).Barrel(0).Way(0, 0, way), "nobody");
                Is(Near, "one barrel " + SupplyMade.N(limit + 0.5) + " m off, another " + SupplyMade.N(limit) + ": he goes to that one", new SupplyYard().Man(0).Barrel(limit + 0.5).Barrel(-limit), "0>1");
                Is(Near, "one man " + SupplyMade.N(limit + 0.5) + " m from the barrel, another " + SupplyMade.N(limit) + ": only that one goes", new SupplyYard().Man(-limit - 0.5).Man(limit).Archers(18).Barrel(0, free: 5), "1>0");
            }

            private void OnFootNotStraight()
            {
                Is(Near, "a barrel 3 m away behind a wall, 60 m on foot: he stays", new SupplyYard().Man(0).Barrel(3).Way(0, 0, 60), "nobody");
                Is(Near, "a barrel right below him in the yard, 8 m deep, 35 m by the stairs: he goes", new SupplyYard().Man(0, z: 8).Barrel(0).Way(0, 0, 35), "0>0");
                Is(Few, "one barrel 5 m away but 30 on foot, another 10 m away and 12 on foot: he goes to the nearer one on foot", new SupplyYard().Man(0).Barrel(5).Barrel(-10).Way(0, 0, 30).Way(0, 1, 12), "0>1");
                Is(Few, "one place, one man 4 m from it but 25 on foot, another 9 m from it and 9 on foot: the one who is nearer on foot goes", new SupplyYard().Man(-4).Man(9).Barrel(0).Way(0, 0, 25), "1>0");
            }

            private void NoWay()
            {
                Is(Near, "no way leads to the barrel 5 m from him: he stays", new SupplyYard().Man(0).Barrel(5).Way(0, 0, double.NaN), "nobody");
                foreach (var order in new[] { new[] { double.NaN, 20, 10 }, new[] { double.NaN, 10, 20 }, new[] { 20, double.NaN, 10 }, new[] { 10, double.NaN, 20 }, new[] { 20, 10, double.NaN }, new[] { 10, 20, double.NaN } })
                {
                    SupplyYard y = new SupplyYard().Man(0).Barrel(1).Barrel(2).Barrel(3);
                    for (int b = 0; b < 3; b++) y.Way(0, b, order[b]);
                    Is(Near, "three barrels, " + string.Join(", ", order.Select(w => double.IsNaN(w) ? "no way" : SupplyMade.N(w) + " m")) + ": he goes to the one 10 m away", y, "0>" + Array.IndexOf(order, 10.0));
                }
                foreach (int turn in new[] { 0, 1, 2, 3 })
                {
                    var y = new SupplyYard().Archers(72);
                    for (int i = 0; i < 8; i++) y.Man(4 + 3 * i, 0);
                    for (int b = 0; b < 4; b++) y.Barrel(7 * b, -3);
                    for (int m = 72; m < 80; m++) for (int b = 0; b < 4; b++) if ((m * 3 + b + turn) % 4 != 0) y.Way(m, b, double.NaN);
                    List<int[]> got = Ask(y);
                    string wrong = Faults(y, got);
                    Check(wrong == "", Near + ": eight men and four barrels, three of four ways lead nowhere: the nearest of the others are found all the same, layout " + turn + " (sent: " + Text(got) + (wrong == "" ? "" : "; " + wrong) + ")");
                }
            }

            // ---------- the nearest first, one man to a place ----------

            private void NearestFirst()
            {
                foreach (int at in new[] { 0, 4, 9 })
                {
                    var y = new SupplyYard();
                    for (int i = 0; i < 10; i++) y.Man(i == at ? 6 : 12 + i);
                    Is(Few, "ten men without arrows, places for all, one may go: the nearest, number " + at + " of the list", y.Barrel(0, free: 10), at + ">0");
                }
                var three = new SupplyYard();
                foreach (double x in new[] { 30.0, 11, 25, 9, 38, 14, 21 }) three.Man(x);
                Is(Few, "three of seven may go: the three nearest", three.Archers(23).Barrel(0, free: 7), "1>0 3>0 5>0");
                Is(Pairs, "one free place, the second in the list stands nearer: he goes, the first stays", new SupplyYard().Man(10).Man(4).Archers(18).Barrel(0), "1>0");
                Is(Pairs, "two men, two barrels, one place each: the nearest pair first, the other man takes the barrel that is left", new SupplyYard().Man(0).Man(0, 1).Archers(18).Barrel(5).Barrel(6).Way(0, 0, 5).Way(0, 1, 6).Way(1, 0, 6.5).Way(1, 1, 30), "0>0 1>1");
                Is(Pairs, "the same, listed the other way round", new SupplyYard().Man(0, 1).Man(0).Archers(18).Barrel(6).Barrel(5).Way(1, 1, 5).Way(1, 0, 6).Way(0, 1, 6.5).Way(0, 0, 30), "0>0 1>1");
                Is(Pairs, "the same, and what is left lies too far for the other: only the nearest pair", new SupplyYard().Man(0).Man(0, 1).Archers(18).Barrel(5).Barrel(6).Way(0, 0, 5).Way(0, 1, 6).Way(1, 0, 6.5).Way(1, 1, 41), "0>0");
                Is(Pairs, "one may go, and each of the two has a barrel of his own: the shorter way counts", new SupplyYard().Man(0).Man(100).Barrel(7).Barrel(94), "1>1");
            }

            private void NoneForTwo()
            {
                Is(Pairs, "three men, one barrel with one free place: one goes", new SupplyYard().Man(5).Man(3).Man(4).Archers(40).Barrel(0), "1>0");
                Is(Pairs, "three men, one barrel with two free places: two go", new SupplyYard().Man(5).Man(3).Man(4).Archers(40).Barrel(0, free: 2), "1>0 2>0");
                Is(Pairs, "three men, the near barrel has one place, the far one two: one here, two there", new SupplyYard().Man(5).Man(3).Man(4).Archers(40).Barrel(0).Barrel(20, free: 2), "0>1 1>0 2>1");
                Is(Pairs, "one man, two barrels with places for ten: he goes once", new SupplyYard().Man(0).Archers(40).Barrel(4, free: 10).Barrel(6, free: 10), "0>0");
                var y = new SupplyYard().Archers(60);
                for (int i = 0; i < 9; i++) y.Man(2 * i, 0);
                for (int b = 0; b < 3; b++) y.Barrel(5 * b, -3, free: 2);
                List<int[]> got = Ask(y);
                Check(got != null && got.Count == 6 && got.GroupBy(p => p[1]).All(g => g.Count() == 2), Pairs + ": nine men without arrows, six may go, three barrels with two free places each: six go, two to each (sent: " + Text(got) + ")");
                var all = new SupplyYard();
                for (int i = 0; i < 300; i++) all.Man(i % 20, i / 20);
                for (int b = 0; b < 3; b++) all.Barrel(5 * b, -3, free: 2);
                got = Ask(all);
                string wrong = Faults(all, got);
                Check(wrong == "" && got.Count > 0, Pairs + ": 300 men without arrows at the same three barrels: somebody goes, no more than two to a barrel (sent: " + Text(got) + (wrong == "" ? "" : "; " + wrong) + ")");
            }

            // ---------- how many ----------

            /// <summary>So many archers. Those who are away already are among them and busy; without arrows are only a few more than may go, so that it is an ordinary case; the others have arrows. Places enough for all.</summary>
            private static SupplyYard Empty(int bows, int away)
            {
                var y = new SupplyYard().Gone(away);
                int empty = Math.Min(bows - away, Math.Max(0, Math.Max(1, bows / 10) - away) + 3);
                for (int i = 0; i < empty; i++) y.Man(2 + i % 10, i / 10 * 0.5);
                return y.Archers(bows - away - empty).Barrel(0, free: bows + 1);
            }

            private void OneInTen()
            {
                foreach (var (bows, may) in new[] { (1, 1), (2, 1), (9, 1), (10, 1), (11, 1), (19, 1), (20, 2), (21, 2), (29, 2), (30, 3), (99, 9), (100, 10), (109, 10), (110, 11) })
                    Many(Few, bows + (bows == 1 ? " archer" : " archers") + ", places for all, nobody away: " + may + (may == 1 ? " goes" : " go"), Empty(bows, 0), may);
            }

            private void HowManyAway()
            {
                foreach (var (bows, away, may) in new[] { (9, 1, 0), (10, 1, 0), (19, 1, 0), (19, 2, 0), (20, 1, 1), (20, 2, 0), (20, 5, 0), (100, 1, 9), (100, 9, 1), (100, 10, 0), (100, 11, 0), (100, 60, 0), (2, 1, 0), (8, 3, 0), (330, 30, 3), (330, 32, 1), (330, 33, 0) })
                    Many(Few, bows + " archers, " + away + " of them away already, and in the list with the others: " + (may == 0 ? "nobody else goes" : may + (may == 1 ? " more goes" : " more go")), Empty(bows, away), may);
                Is(Few, "somebody is away, and he is the only one who may be: the man right beside a barrel stays", new SupplyYard().Man(0).Archers(8).Gone(1).Barrel(0.5, free: 3), "nobody");
                var wrong = new List<string>();
                int most = Math.Min(250, SupplyMade.Crowds), asked = 0;
                for (int bows = 1; bows <= most; bows++)
                    foreach (int away in new[] { 0, 1, bows / 10 - 2, bows / 10 - 1, bows / 10, bows / 10 + 1, bows }.Where(a => a >= 0 && a <= bows && (bows <= 110 || a >= bows / 10 - 2)).Distinct())
                    {
                        asked++;
                        int may = Math.Min(Math.Max(0, Math.Max(1, bows / 10) - away), bows - away), got = Ask(Empty(bows, away))?.Count ?? -1;
                        if (got != may) wrong.Add(bows + " archers, " + away + " away: " + got + ", not " + may);
                    }
                Check(wrong.Count == 0, Few + ": from 1 to " + most + " archers, from few of them away up to all, " + asked + " cases: never more away than one in ten rounded down, always at least one (" + SupplyMade.Wrong(wrong) + ")");
            }

            /// <summary>Of whom one in ten: of all the formation's men with a bow or crossbow, whatever they have left and whatever they do.</summary>
            private void WhoCounts()
            {
                Many(Few, "a hundred archers, three of them without arrows: all three go, for ten may", new SupplyYard().Man(1).Man(2).Man(3).Archers(97).Barrel(0, free: 9), 3);
                Many(Few, "twenty archers, two of them without arrows: both go", new SupplyYard().Man(1).Man(2).Archers(18).Barrel(0, free: 9), 2);
                Many(Few, "nineteen archers, two of them without arrows: one goes", new SupplyYard().Man(1).Man(2).Archers(17).Barrel(0, free: 9), 1);
                var few = new SupplyYard().Foot(91);
                for (int i = 0; i < 9; i++) few.Man(i + 1);
                Many(Few, "nine archers among 91 foot soldiers, none with an arrow left: the foot soldiers don't count, one goes", few.Barrel(0, free: 9), 1);
                var busy = new SupplyYard();
                for (int i = 0; i < 20; i++) busy.Man(1 + i, busy: i < 10);
                Many(Few, "twenty archers without arrows, ten of them busy at engines and nobody at a barrel: two go; who is busy counts as one of the formation's archers, not as one who is away", busy.Barrel(0, free: 9), 2);
                var close = new SupplyYard();
                for (int i = 0; i < 20; i++) close.Man(1 + i, enemy: i < 10);
                Is(Few, "twenty archers without arrows, enemies near the ten foremost: two of the others go", close.Barrel(0, free: 9), "10>0 11>0");
            }

            // ---------- the odd cases ----------

            private void NoneAtAll()
            {
                Is(Pairs, "no men: an empty list", new SupplyYard().Barrel(0), "nobody");
                Is(Pairs, "neither men nor barrels: an empty list", new SupplyYard(), "nobody");
                foreach (int away in new[] { 0, 3 }) Is(Pairs, "no barrels, " + away + " away: an empty list", new SupplyYard().Man(0).Gone(away), "nobody");
                Is(Pairs, "all there are are away: an empty list", new SupplyYard().Gone(4).Barrel(0, free: 9), "nobody");
                Is(Pairs, "only foot soldiers: an empty list, though at least one archer may always go", new SupplyYard().Foot(30).Barrel(0, free: 9), "nobody");
                Is(Pairs, "everybody has arrows: an empty list", new SupplyYard().Archers(40).Barrel(0, free: 9), "nobody");
            }

            /// <summary>All at the same distance: whoever goes is right, as long as it is the same again.</summary>
            private void AllAlike()
            {
                var y = new SupplyYard().Archers(30);
                for (int i = 0; i < 10; i++) y.Man(0);
                y.Barrel(10, free: 2).Barrel(-10, free: 2).Barrel(0, 10, free: 2);
                List<int[]> got = Ask(y);
                string wrong = Faults(y, got);
                Check(wrong == "" && got.Count == 4, Pairs + ": ten men on one spot, four may go, three barrels equally far: four go, whichever, each once, no more than two to a barrel (sent: " + Text(got) + (wrong == "" ? "" : "; " + wrong) + ")");
            }

            // ---------- by chance ----------

            private sealed class Rule { public string Id, What; public Func<SupplyYard, List<int[]>, string> Look; }
            private static readonly Rule[] Rules =
            {
                new Rule { Id = Who, What = "only men with a bow or crossbow go, without an arrow left, and not busy", Look = (y, got) => First(got, p => !y.Men[p[0]].Bow || y.Men[p[0]].Arrows > 0 || y.Men[p[0]].Busy, p => p[0] + " went: " + SupplyMade.Look(y.Men[p[0]])) },
                new Rule { Id = Enemy, What = "nobody goes with an enemy near him, nobody to a barrel with an enemy near it", Look = (y, got) => First(got, p => y.Men[p[0]].Enemy || y.Barrels[p[1]].Enemy, p => p[0] + ">" + p[1] + " though an enemy is near") },
                new Rule { Id = Near, What = "nobody goes farther than allowed on foot, nor where no way leads", Look = (y, got) => First(got, p => !y.Reaches(p[0], p[1]), p => p[0] + ">" + p[1] + " over " + y.Of(p[0], p[1]).ToString(CultureInfo.InvariantCulture) + " m") },
                new Rule { Id = Pairs, What = "no man goes twice", Look = (y, got) => got.GroupBy(p => p[0]).Where(g => g.Count() > 1).Select(g => "man " + g.Key + " goes " + g.Count() + " times").FirstOrDefault() },
                new Rule { Id = Pairs, What = "never more go to a barrel than it has free places", Look = (y, got) => got.GroupBy(p => p[1]).Where(g => g.Count() > y.Barrels[g.Key].Free).Select(g => g.Count() + " to barrel " + g.Key + " with " + y.Barrels[g.Key].Free + " free").FirstOrDefault() },
                new Rule { Id = Few, What = "with those who are away already never more than one in ten, and at least one", Look = (y, got) => got.Count > y.May ? got.Count + " go, " + y.May + " may (" + y.Bows + " archers, " + y.Away + " away)" : null },
                new Rule { Id = Few, What = "the nearest pairs first, and nobody stays who could go", Look = Passed }
            };
            private static string First(List<int[]> got, Func<int[], bool> wrong, Func<int[], string> say) { int[] p = got.FirstOrDefault(wrong); return p == null ? null : say(p); }

            /// <summary>
            /// A pair that could have gone and didn't, though nothing nearer stood in its way: neither the man's own way, nor the men at that barrel, nor that enough go already.
            /// In a large crowd one look doesn't ask for all ways, so there I look only at those it did ask for.
            /// </summary>
            private static string Passed(SupplyYard y, List<int[]> got)
            {
                const double same = 1e-4;
                double farthest = got.Count == 0 ? double.NegativeInfinity : got.Max(p => y.Of(p[0], p[1]));
                bool enough = got.Count >= y.May;
                if (y.May == 0) return null;
                bool ordinary = y.Ordinary;
                for (int m = 0; m < y.Men.Count; m++)
                {
                    if (!y.Goes(m)) continue;
                    int[] his = got.FirstOrDefault(p => p[0] == m);
                    for (int b = 0; b < y.Barrels.Count; b++)
                    {
                        if (!y.Serves(b) || !y.Reaches(m, b) || his != null && his[1] == b || !ordinary && !y.Known.Contains((m, b))) continue;
                        double way = y.Of(m, b) + same;
                        if (his != null && y.Of(his[0], his[1]) <= way) continue;
                        int[][] there = got.Where(p => p[1] == b).ToArray();
                        if (there.Length >= y.Barrels[b].Free && there.All(p => y.Of(p[0], p[1]) <= way)) continue;
                        if (enough && farthest <= way) continue;
                        return m + ">" + b + " over " + SupplyMade.N(y.Of(m, b)) + " m was passed over (sent: " + Text(got) + ")";
                    }
                }
                return null;
            }
            private static string Shape(SupplyYard y, List<int[]> got) => got == null ? "null instead of a list" : First(got, p => p == null || p.Length != 2 || p[0] < 0 || p[0] >= y.Men.Count || p[1] < 0 || p[1] >= y.Barrels.Count, p => "a pair that is none: " + (p == null ? "null" : string.Join(">", p)));

            /// <summary>A formation made up by chance. An ordinary one has up to eight men without arrows and up to four barrels, the others arrows or no bow; a large one has them in any number.</summary>
            private static SupplyYard Crowd(Random dice, int number, bool ties, bool large)
            {
                var y = new SupplyYard();
                double trouble = new[] { 0, 0.1, 0.3 }[dice.Next(3)];
                bool Some(double share) => dice.NextDouble() < share;
                double Y() => dice.NextDouble() * 25;
                double Z() => dice.Next(3) == 0 ? 8 : 0;
                int others = large ? 0 : dice.Next(4) == 0 ? dice.Next(12) : dice.Next(100), few = large ? number % 12 == 1 ? 200 + dice.Next(200) : 20 + dice.Next(90) : dice.Next(9), barrels = large ? 1 + dice.Next(10) : number % 12 == 5 ? 0 : 1 + dice.Next(4);
                double bows = large ? new[] { 1, 0.9, 0.5 }[dice.Next(3)] : 0.95, empty = large ? new[] { 1, 0.5, 0.2 }[dice.Next(3)] : 0.95;
                for (int i = 0; i < few; i++) y.Man(dice.NextDouble() * 60, Y(), Some(bows), Some(empty) ? 0 : 1 + dice.Next(40), Some(trouble), Some(trouble), Z());
                for (int i = 0; i < others; i++) { bool bow = Some(0.8); y.Man(dice.NextDouble() * 60, Y(), bow, bow ? 1 + dice.Next(40) : 0, Some(trouble), Some(trouble), Z()); }
                if (dice.Next(2) == 0) y.Gone(dice.Next(Math.Max(1, y.Bows / 10) + 2));
                y.Men = SupplyMade.Mixed(y.Men, dice);
                for (int b = 0; b < barrels; b++) y.Barrel(dice.NextDouble() * 60, Y(), dice.Next(4), Some(trouble / 2), Z());
                for (int m = 0; m < y.Men.Count; m++)
                    for (int b = 0; b < barrels; b++)
                    {
                        double way = y.Straight(m, b) * (1 + dice.NextDouble() * 1.5) + (y.Men[m].Z != y.Barrels[b].Z ? 10 : 0);
                        y.Way(m, b, dice.Next(10) == 0 ? double.NaN : ties ? Math.Ceiling(way) : way);
                    }
                return y;
            }

            private void ByChance()
            {
                foreach (bool large in new[] { false, true })
                {
                    var dice = new Random(large ? 828 : 827);
                    int crowds = large ? SupplyMade.Crowds / 4 : SupplyMade.Crowds;
                    var wrong = Rules.Select(k => new List<string>()).ToArray();
                    var shape = new List<string>();
                    int went = 0, full = 0, tenth = 0, asked = 0, all = 0;
                    for (int i = 0; i < crowds; i++)
                    {
                        SupplyYard y = Crowd(dice, i, i % 3 == 0, large);
                        if (!large && !y.Ordinary) throw new InvalidOperationException("my own mistake: crowd " + i + " isn't an ordinary one");
                        List<int[]> got = Ask(y);
                        asked += y.Asked / 2; all += y.Men.Count * y.Barrels.Count;   // it is asked twice
                        string odd = Shape(y, got);
                        if (odd != null) { shape.Add("crowd " + i + ": " + odd); continue; }
                        if (got.Count > 0) went++;
                        if (got.Count > 0 && got.Count == y.May) tenth++;
                        if (got.GroupBy(p => p[1]).Any(g => g.Count() == y.Barrels[g.Key].Free)) full++;
                        for (int r = 0; r < Rules.Length; r++) { string f = Rules[r].Look(y, got); if (f != null) wrong[r].Add("crowd " + i + ": " + f); }
                    }
                    string say = crowds + (large ? " large" : " ordinary") + " crowds by chance, somebody goes in " + went + ", as many as may in " + tenth + ", a barrel is full in " + full + ", " + asked + " of " + all + " ways asked for: ";
                    Check(shape.Count == 0, Pairs + ": " + say + "always a list, each pair a man's number and a barrel's (" + SupplyMade.Wrong(shape) + ")");
                    for (int r = 0; r < Rules.Length; r++) Check(wrong[r].Count == 0, Rules[r].Id + ": " + say + (r == Rules.Length - 1 && large ? "of the ways it asked for the nearest pairs first, and nobody stays who could go by them" : Rules[r].What) + " (" + SupplyMade.Wrong(wrong[r]) + ")");
                }
            }

            /// <summary>No two ways are equally long here, so there is only one right answer, in whatever order they are listed.</summary>
            private void OtherOrder()
            {
                int crowds = SupplyMade.Crowds / 4;
                var dice = new Random(1227);
                var wrong = new List<string>();
                int went = 0;
                for (int i = 0; i < crowds; i++)
                {
                    SupplyYard y = Crowd(dice, i, false, false), other = y.InOrder(SupplyMade.Mixed(y.Men, dice), SupplyMade.Mixed(y.Barrels, dice));
                    List<int[]> a = Ask(y), b = Ask(other);
                    if (Shape(y, a) != null || Shape(other, b) != null) { wrong.Add("crowd " + i + ": no proper answer"); continue; }
                    string back = Text(b.Select(p => new[] { y.Men.IndexOf(other.Men[p[0]]), y.Barrels.IndexOf(other.Barrels[p[1]]) }).ToList());
                    if (a.Count > 0) went++;
                    if (Text(a) != back) wrong.Add("crowd " + i + ": " + Text(a) + ", listed otherwise " + back);
                }
                Check(wrong.Count == 0, Pairs + ": " + crowds + " crowds by chance, somebody goes in " + went + ": the same men go to the same barrels, in whatever order they are listed (" + SupplyMade.Wrong(wrong) + ")");
            }

            private void OneMoreAway()
            {
                int crowds = SupplyMade.Crowds / 4;
                var dice = new Random(411);
                List<string> wrong = new List<string>(), foot = new List<string>();
                int fewer = 0;
                for (int i = 0; i < crowds; i++)
                {
                    // one of his archers works at an engine, later he is at a barrel instead: the same list, one more away
                    SupplyYard y = Crowd(dice, i, false, false).Man(1, 1, busy: true);
                    List<int[]> a = Ask(y);
                    if (Shape(y, a) != null) { wrong.Add("crowd " + i + ": no proper answer"); continue; }
                    string now = Text(a), left = Text(a.OrderBy(p => y.Of(p[0], p[1])).Take(Math.Max(0, y.May - 1)).ToList());
                    y.Away++;
                    string then = Text(Ask(y));
                    if (then != now) fewer++;
                    if (then != left) wrong.Add("crowd " + i + ": " + now + ", with one more away " + then);
                    y.Away--;
                    string more = Text(Ask(y.Foot(35)));
                    if (more != now) foot.Add("crowd " + i + ": " + now + ", with 35 foot soldiers more " + more);
                }
                Check(wrong.Count == 0, Few + ": " + crowds + " crowds by chance, asked again with one more away: the same go, but for the farthest where as many as may went before; fewer in " + fewer + " (" + SupplyMade.Wrong(wrong) + ")");
                Check(foot.Count == 0, Few + ": the same crowds with 35 foot soldiers more: they change nothing (" + SupplyMade.Wrong(foot) + ")");
            }

            /// <summary>The same crowd anywhere on a map, also where the ground lies below zero.</summary>
            private void AtAnyPlace()
            {
                foreach (var (x, z) in new[] { (900.0, 60.0), (-450.0, -12.0) })
                    Is(Near, "the same men and barrels at " + SupplyMade.N(x) + ", height " + SupplyMade.N(z) + ": three men, the two nearest go", new SupplyYard().Man(x + 9, x, z: z).Man(x + 3, x, z: z).Man(x - 5, x, z: z).Man(x + 60, x, z: z).Archers(20).Barrel(x, x, free: 5, z: z), "1>0 2>0");
            }

            /// <summary>
            /// Each way on foot is work for the game: they are asked for one after the other, the nearest barrel in a straight line first, and no more than the choice needs. How many that are is the build's own business;
            /// where the ways are good I ask that it is far below men times barrels. Where hardly one of them leads anywhere the choice may need many, over several frames: there I only write down how many it was.
            /// </summary>
            private void FewWays()
            {
                const int men = 330, barrels = 10;
                foreach (string ways in new[] { "all ways are straight", "no way leads to any barrel", "every way is a little too long", "one way in ten leads to its barrel" })
                {
                    var y = new SupplyYard();
                    for (int i = 0; i < men; i++) y.Man(i % 30, i / 30);
                    for (int b = 0; b < barrels; b++) y.Barrel(3 * b, -4, free: 2);
                    if (ways[0] != 'a') for (int m = 0; m < men; m++) for (int b = 0; b < barrels; b++) if (ways[0] != 'o' || (m * 3 + b) % 10 != 0) y.Way(m, b, ways[0] == 'e' ? SupplyYard.Near + 1 : double.NaN);
                    List<int[]> got = Ask(y);
                    int asked = y.Asked / 2;                    // it is asked twice
                    if (ways[0] == 'a') Check(asked <= men * barrels / 5, Pairs + ": " + men + " archers without arrows, ten barrels, " + ways + ": far fewer ways on foot are asked for than the " + men * barrels + " there are, no more than one in five (" + asked + ")");
                    string wrong = Faults(y, got);
                    bool some = ways[0] != 'a' || got != null && got.Count > 0;
                    Check(wrong == "" && some, Pairs + ": the same crowd, " + ways + ": " + (ways[0] == 'a' ? "somebody goes, and " : "") + "who goes may go (" + asked + " ways asked for; sent: " + Text(got) + (wrong == "" ? "" : "; " + wrong) + ")");
                    if (ways[0] != 'a') continue;
                    var watch = new Stopwatch();
                    double best = double.MaxValue;
                    for (int i = 0; i < 60; i++) { watch.Restart(); SupplyMade.AskBarrels(y.Men, y.Barrels, 0, y.OnFoot); best = Math.Min(best, watch.Elapsed.TotalMilliseconds); }
                    Check(best < 2, "contract 9, work in a frame: the same crowd, with ways that cost nothing: less than 2 ms (" + SupplyMade.N(best) + " ms at best of sixty)");
                }
                // few men, few barrels: that only a few ways are asked for costs nobody his barrel
                Is(Few, "one man, the three barrels nearest in a straight line lie behind a wall, 50 to 70 m on foot; the fourth is 20 m away, straight and on foot: he goes there", new SupplyYard().Man(0).Barrel(3).Barrel(4).Barrel(5).Barrel(-20).Way(0, 0, 50).Way(0, 1, 60).Way(0, 2, 70), "0>3");
                Is(Few, "the same, and no way at all leads to the first three", new SupplyYard().Man(0).Barrel(3).Barrel(4).Barrel(5).Barrel(-20).Way(0, 0, double.NaN).Way(0, 1, double.NaN).Way(0, 2, double.NaN), "0>3");
                var yard = new SupplyYard().Archers(74);
                for (int i = 0; i < 6; i++) yard.Man(i, 0, z: 8);
                yard.Barrel(2, 1, free: 6).Barrel(4, 1, free: 6).Barrel(30, 0, free: 6, z: 8);
                for (int m = 74; m < 80; m++) yard.Way(m, 0, 55).Way(m, 1, 55);
                Is(Few, "six men on a wall, two barrels right below them in the yard, 55 m by the stairs, one on the wall about 30 m along it: all six go to that one", yard, "74>2 75>2 76>2 77>2 78>2 79>2");
                var eight = new SupplyYard().Archers(72);
                for (int i = 0; i < 8; i++) eight.Man(i, 0);
                for (int b = 0; b < 4; b++) eight.Barrel(2 * b, 2, free: 2);
                List<int[]> sent = Ask(eight);
                string fault = Faults(eight, sent);
                Check(fault == "" && sent.Count == 8, Few + ": eight men, four barrels with two free places each, eight may go: all eight go (sent: " + Text(sent) + (fault == "" ? "" : "; " + fault) + ")");
            }

            private void TheSameAgain()
            {
                Check(_twice.Count == 0, Pairs + ": the same question asked again gets the same answer, in all " + _questions + " cases above (" + SupplyMade.Wrong(_twice) + ")");
                Check(_touched.Count == 0, Pairs + ": asking changes neither the men nor the barrels, in none of them (" + (_touched.Count == 0 ? "all right" : _touched.Count + " times, first " + _touched[0].Substring(0, Math.Min(200, _touched[0].Length))) + ")");
                Check(_odd.Count == 0, Pairs + ": a way is asked for from a man to a barrel, both by their numbers in the lists (" + SupplyMade.Wrong(_odd) + ")");
            }
        }

        // ---------- stones ----------

        private sealed class SupplyStonesBench
        {
            // no constant, so that I can try a wrong one
            internal static double Reach = 25;
            private const string Which = "battle-shaped.stones", Near = "battle-shaped.stones-near", Pile = "contract 8, Stones";
            private readonly List<string> _twice = new List<string>(), _touched = new List<string>();
            private int _questions;

            public void Run()
            {
                foreach (Action part in new Action[] { TheNearest, ByItsNearestMan, HowNear, HeightCounts, EnoughMen, EmptyOnes, WhoTheyAre, EquallyNear, WhoLeaves, ByChance, OtherOrder, TheSameAgain }) SupplyMade.Part("Stones", part);
            }

            private static SupplyMan M(double x, double y = 0, double z = 0, bool bow = false, int arrows = 0, bool enemy = false) => new SupplyMan { X = x, Y = y, Z = z, Bow = bow, Arrows = arrows, Enemy = enemy };
            private static IList<SupplyMan> F(params SupplyMan[] men) => men.ToList();
            /// <summary>So many men in a row, the nearest of them this far from the pile at 0, 0, 0.</summary>
            private static IList<SupplyMan> Row(double near, int many) => Enumerable.Range(0, many).Select(i => M(near + i)).Reverse().ToList();
            private static string Look(IList<IList<SupplyMan>> all) => string.Join(" | ", all.Select(f => string.Join("; ", f.Select(SupplyMade.Look))));

            private int Ask(int places, double x, double y, double z, params IList<SupplyMan>[] all)
            {
                _questions++;
                IList<IList<SupplyMan>> list = all.ToList();
                string before = Look(list);
                int got = SupplyMade.AskStones(list, x, y, z, places);
                if (Look(list) != before) _touched.Add(before);
                int again = SupplyMade.AskStones(list, x, y, z, places);
                if (got != again) _twice.Add(got + ", then " + again);
                return got;
            }
            private void Is(string id, string what, int expected, int places, params IList<SupplyMan>[] all)
            {
                int got = Ask(places, 0, 0, 0, all);
                Check(got == expected, id + ": " + what + " (" + (got == -1 ? "nobody" : "formation " + got) + (got == expected ? "" : ", not " + (expected == -1 ? "nobody" : "formation " + expected)) + ")");
            }

            private void TheNearest()
            {
                Is(Which, "one formation 10 m from a pile with two places: it sends men", 0, 2, Row(10, 5));
                Is(Which, "a pile with one place, one formation 10 m from it: it sends one", 0, 1, Row(10, 5));
                Is(Which, "three formations 12, 6 and 9 m away: the one 6 m away", 1, 2, Row(12, 5), Row(6, 5), Row(9, 5));
                Is(Which, "the nearest is the first of the list", 0, 2, Row(6, 5), Row(12, 5), Row(9, 5));
                Is(Which, "the nearest is the last of the list", 2, 2, Row(12, 5), Row(9, 5), Row(6, 5));
                Is(Which, "a hundred men 12 m away, two men 11 m away: the two", 1, 2, Row(12, 100), Row(11, 2));
            }

            private void ByItsNearestMan()
            {
                Is(Which, "one formation has a man 5 m from the pile and the others 60 to 80 m away, another stands with all its men 8 to 9 m away: the nearest man counts, not the middle", 0, 2, F(M(80), M(60), M(5), M(70)), F(M(8), M(8, 1), M(9), M(9, 1)));
                Is(Which, "the same, listed the other way round", 1, 2, F(M(8), M(8, 1), M(9), M(9, 1)), F(M(80), M(60), M(5), M(70)));
                Is(Which, "a formation on both sides of the pile, its middle right at it, its nearest man 10 m away, another 7 m away: that one", 1, 2, F(M(-10), M(10), M(-11), M(11)), F(M(7), M(8)));
            }

            private void HowNear()
            {
                foreach (double at in new[] { 0, 1, Reach - 0.01, Reach }) Is(Near, "the nearest man " + SupplyMade.N(at) + " m from the pile, " + SupplyMade.N(Reach) + " are allowed: they throw", 0, 2, Row(at, 4));
                foreach (double at in new[] { Reach + 0.01, Reach + 1, 60, 1000 }) Is(Near, "the nearest man " + SupplyMade.N(at) + " m from the pile, more than the " + SupplyMade.N(Reach) + " allowed: nobody throws", -1, 2, Row(at, 4));
                foreach (var (x, y) in new[] { (0.0, 25.0), (-25.0, 0.0), (0.0, -25.0), (15.0, 20.0), (-24.0, 7.0) }) Is(Near, "25 m off at " + SupplyMade.N(x) + ", " + SupplyMade.N(y) + ": straight and in any direction, they throw", 0, 1, F(M(x, y)));
                Is(Near, "20 m along and 20 m across, 28 m in all: nobody throws", -1, 1, F(M(20, 20)));
                Is(Near, "one formation 26 m away, one exactly 25: that one", 1, 2, Row(26, 9), Row(25, 2));
                Is(Near, "the nearest man 24 m away, the second 200: the nearest counts, and there are two: they throw", 0, 2, F(M(200), M(24)));
                int got = Ask(2, 512, -301, 14, Row(3, 5), F(M(500, -301, 14), M(499, -301, 14)));
                Check(got == 1, Near + ": the pile stands at 512, -301 and 14 high, one formation 12 m from it, another near where the map begins: the one at the pile (" + got + ")");
            }

            /// <summary>Straight from the man to the pile, up and down too.</summary>
            private void HeightCounts()
            {
                Is(Near, "24 m across and 7 m below the pile, that is 25 straight: they throw", 0, 1, F(M(24, 0, -7)));
                Is(Near, "24 m across and 8 m below the pile, that is 25.3 straight: nobody throws", -1, 1, F(M(24, 0, -8)));
                Is(Near, "right below it, 26 m deep: nobody throws", -1, 1, F(M(0, 0, -26)));
                Is(Near, "9 and 12 m across and 20 m above it, that is 25 straight: they throw", 0, 1, F(M(9, 12, 20)));
                Is(Which, "one formation in the yard 3 m from the pile across and 12 below it, another on the wall 8 m from it: the one on the wall is nearer", 1, 2, F(M(3, 0, -12), M(4, 0, -12), M(5, 0, -12)), F(M(8), M(9), M(10)));
            }

            private void EnoughMen()
            {
                Is(Which, "one man 3 m from a pile with two places, another formation of two 10 m from it: the one that has enough men", 1, 2, Row(3, 1), Row(10, 2));
                Is(Which, "the same at a pile with one place: the nearest, one man is enough", 0, 1, Row(3, 1), Row(10, 2));
                Is(Which, "two places and exactly two men: they throw", 0, 2, Row(3, 2));
                Is(Which, "two places and a single man: nobody throws", -1, 2, Row(3, 1));
                Is(Which, "two places and two formations of one man each: nobody throws, they don't add up", -1, 2, Row(3, 1), Row(4, 1));
                Is(Which, "the nearest has too few men, the next is 30 m away: nobody throws", -1, 2, Row(3, 1), Row(30, 20));
                Is(Which, "the two nearest have too few men, the third has enough: the third", 2, 2, Row(3, 1), Row(5, 1), Row(9, 3), Row(12, 30));
                Is(Which, "three places and three men 9 m away, two men 3 m away: the three", 1, 3, Row(3, 2), Row(9, 3));
            }

            private void EmptyOnes()
            {
                Is(Pile, "no formation at all: -1", -1, 2);
                Is(Pile, "one formation without a free man: -1", -1, 1, F());
                Is(Pile, "three formations without a free man: -1", -1, 2, F(), F(), F());
                Is(Pile, "an empty formation before the one that stands there: the number is the one in the list, 1", 1, 2, F(), Row(10, 5));
                Is(Pile, "empty ones before, between and behind: number 3", 3, 2, F(), Row(20, 5), F(), Row(10, 5), F());
            }

            /// <summary>Whether a man has a bow, arrows, or an enemy near him makes no difference to his throwing stones: attackers stand right under the pile.</summary>
            private void WhoTheyAre()
            {
                Is(Pile, "enemies stand near every man of the nearest formation, as they do when attackers are under the pile: it throws all the same", 0, 2, F(M(4, enemy: true), M(5, enemy: true)), Row(12, 5));
                Is(Pile, "enemies near all men of the only formation: it throws", 0, 1, F(M(4, enemy: true), M(5, enemy: true)));
                Is(Pile, "archers with full quivers 4 m away, foot soldiers 12 m away: the archers", 0, 2, F(M(4, bow: true, arrows: 30), M(5, bow: true, arrows: 30)), Row(12, 5));
                Is(Pile, "archers without an arrow 4 m away: they throw", 0, 2, F(M(4, bow: true), M(5, bow: true)), Row(12, 5));
                Is(Pile, "foot soldiers 4 m away, archers 12 m away: the foot soldiers", 0, 2, Row(4, 5), F(M(12, bow: true, arrows: 30), M(13, bow: true, arrows: 30)));
            }

            private void EquallyNear()
            {
                int got = Ask(2, 0, 0, 0, Row(30, 5), F(M(8), M(9)), F(M(-8), M(0, 9)), F(M(0, 8), M(0, 9)));
                Check(got >= 1 && got <= 3, Pile + ": three formations equally near, a fourth farther: one of the three, whichever (" + got + ")");
                Is(Pile, "two equally near, the first has too few men: the second", 1, 2, F(M(8)), F(M(-8), M(-9)));
                Is(Pile, "two equally near, the second has too few men: the first", 0, 2, F(M(-8), M(-9)), F(M(8)));
            }

            /// <summary>SupplyMan.Leaves, by its name: the contract has it since Dec 27, a build may not have it yet.</summary>
            private static readonly FieldInfo LeavesField = typeof(SupplyMan).GetField("Leaves", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            private static SupplyMan L(double x, double y = 0, double z = 0) { SupplyMan m = M(x, y, z); LeavesField.SetValue(m, true); return m; }

            /// <summary>Whose own place lies farther than 25 m from the pile isn't near it, wherever he is at that moment; among the men of his formation he counts.</summary>
            private void WhoLeaves()
            {
                const string id = "battle-shaped.stones-passing";
                Check(LeavesField != null && LeavesField.FieldType == typeof(bool), "contract 8: SupplyMan says of each man whether his own place lies away from the pile, Leaves (" + (LeavesField == null ? "not built yet" : LeavesField.FieldType.Name) + ")");
                if (LeavesField == null) return;
                Is(id, "five men 3 to 7 m from the pile, all on their way to a place far from it: nobody throws", -1, 2, F(L(3), L(4), L(5), L(6), L(7)));
                Is(id, "the same at a pile with one place: nobody", -1, 1, F(L(3), L(4), L(5), L(6), L(7)));
                Is(id, "they pass, and another formation stands at its place 20 m from the pile: that one", 1, 2, F(L(3), L(4), L(5)), Row(20, 4));
                Is(id, "they pass, and the only other one stands 26 m from the pile: nobody", -1, 2, F(L(3), L(4), L(5)), Row(26, 4));
                Is(id, "a long line: the places of two of its men lie beside the pile, those of ten others far from it, its middle too: it throws", 0, 2, F(M(4), M(9), L(28), L(33), L(38), L(43), L(48), L(53), L(58), L(63), L(68), L(73)));
                Is(id, "a single man's place lies beside the pile, the others' far from it, and the pile has two places: those count among the men, so it throws", 0, 2, F(M(4), L(28), L(33)));
                Is(id, "a single man in all, his place beside the pile, two places: too few", -1, 2, F(M(4)));
                Is(id, "one formation has a man 3 m from the pile who goes elsewhere and one 12 m from it who stays, another stands 8 m from it: whoever leaves isn't the nearest, so the other", 1, 2, F(L(3), M(12), M(13)), Row(8, 3));
                Is(id, "the same, and the other stands 15 m from it: the one whose man stays 12 m from it", 0, 2, F(L(3), M(12), M(13)), Row(15, 3));
                Is(id, "whoever stays stands 26 m from the pile, whoever leaves 2 m from it: nobody", -1, 2, F(L(2), L(3), M(26), M(27)));
                // by chance: the same as if whoever leaves stood a kilometre away
                var dice = new Random(27);
                var wrong = new List<string>();
                int threw = 0, turned = 0, crowds = SupplyMade.Crowds / 4;
                for (int i = 0; i < crowds; i++)
                {
                    IList<SupplyMan>[] all = Crowd(dice, 0, 0, 0);
                    int before = Ask(2, 0, 0, 0, all);
                    foreach (IList<SupplyMan> f in all) { int all1 = dice.Next(3); foreach (SupplyMan m in f) if (all1 == 0 || all1 == 1 && dice.Next(2) == 0) LeavesField.SetValue(m, true); }
                    IList<SupplyMan>[] far = all.Select(f => (IList<SupplyMan>)f.Select(m => (bool)LeavesField.GetValue(m) ? M(1000 + m.X, m.Y, m.Z, m.Bow, m.Arrows, m.Enemy) : m).ToList()).ToArray();
                    int a = Ask(2, 0, 0, 0, all), b = Ask(2, 0, 0, 0, far);
                    if (a >= 0) threw++;
                    if (a != before) turned++;
                    if (a != b) wrong.Add("castle " + i + ": " + a + ", with those who leave a kilometre away " + b);
                }
                Check(wrong.Count == 0 && turned > 0, id + ": " + crowds + " castles by chance, somebody throws in " + threw + ", and in " + turned + " it is another formation or none because of those who leave: always the same as if these stood far away (" + SupplyMade.Wrong(wrong) + ")");
            }

            private static IList<SupplyMan>[] Crowd(Random dice, double x, double y, double z)
            {
                var all = new IList<SupplyMan>[dice.Next(9)];
                for (int f = 0; f < all.Length; f++)
                {
                    double mx = x + (dice.NextDouble() - 0.5) * 90, my = y + (dice.NextDouble() - 0.5) * 60, mz = z + new[] { 0, 0, -8, -14, 5 }[dice.Next(5)];
                    int many = dice.Next(4) == 0 ? dice.Next(3) : dice.Next(25);
                    all[f] = Enumerable.Range(0, many).Select(i => M(mx + (dice.NextDouble() - 0.5) * 24, my + (dice.NextDouble() - 0.5) * 12, mz, dice.Next(2) == 0, dice.Next(3) == 0 ? 0 : dice.Next(30), dice.Next(3) == 0)).ToList();
                }
                return all;
            }

            private void ByChance()
            {
                var dice = new Random(25);
                List<string> none = new List<string>(), far = new List<string>(), few = new List<string>(), nearer = new List<string>();
                int crowds = SupplyMade.Crowds;
                int threw = 0, small = 0;
                for (int i = 0; i < crowds; i++)
                {
                    double x = dice.Next(1000), y = dice.Next(1000), z = dice.Next(-5, 40);
                    int places = 1 + dice.Next(2);
                    IList<SupplyMan>[] all = Crowd(dice, x, y, z);
                    double[] at = all.Select(f => f.Count == 0 ? double.PositiveInfinity : f.Min(m => SupplyMade.Far(m, x, y, z))).ToArray();
                    int got = Ask(places, x, y, z, all);
                    string castle = "castle " + i + ", " + places + (places == 1 ? " place: " : " places: ") + got + " of " + string.Join(", ", all.Select((f, k) => f.Count + " men at " + SupplyMade.N(at[k])));
                    int[] could = Enumerable.Range(0, all.Length).Where(k => all[k].Count >= places && at[k] <= Reach).ToArray();
                    if (got < -1 || got >= all.Length || got == -1 != (could.Length == 0)) { none.Add(castle); continue; }
                    if (got == -1) continue;
                    threw++;
                    if (Enumerable.Range(0, all.Length).Any(k => at[k] < at[got] && all[k].Count > 0)) small++;
                    if (at[got] > Reach) far.Add(castle);
                    if (all[got].Count < places) few.Add(castle);
                    if (could.Any(k => at[k] < at[got] - 1e-4)) nearer.Add(castle);
                }
                string say = crowds + " castles by chance, somebody throws in " + threw + ", in " + small + " of them somebody nearer had too few men: ";
                Check(none.Count == 0, Pile + ": " + say + "-1 when no formation could send men, and only then (" + SupplyMade.Wrong(none) + ")");
                Check(far.Count == 0, Near + ": " + say + "never one whose nearest man is farther than allowed (" + SupplyMade.Wrong(far) + ")");
                Check(few.Count == 0, Which + ": " + say + "never one with fewer free men than the pile has places (" + SupplyMade.Wrong(few) + ")");
                Check(nearer.Count == 0, Which + ": " + say + "never one while another that could has a man nearer (" + SupplyMade.Wrong(nearer) + ")");
            }

            private void OtherOrder()
            {
                int crowds = SupplyMade.Crowds / 4;
                var dice = new Random(52);
                var wrong = new List<string>();
                int threw = 0;
                for (int i = 0; i < crowds; i++)
                {
                    IList<SupplyMan>[] all = Crowd(dice, 100, 100, 10), other = SupplyMade.Mixed(all, dice).Select(f => (IList<SupplyMan>)SupplyMade.Mixed(f, dice)).ToArray();
                    int a = Ask(2, 100, 100, 10, all), b = Ask(2, 100, 100, 10, other);
                    if (a >= 0) threw++;
                    bool same = a == -1 ? b == -1 : a < all.Length && b >= 0 && b < other.Length && all[a].Count > 0 && other[b].Contains(all[a][0]);
                    if (!same) wrong.Add("castle " + i + ": " + a + ", listed otherwise " + b);
                }
                Check(wrong.Count == 0, Pile + ": " + crowds + " castles by chance, somebody throws in " + threw + ": the same formation, in whatever order the formations and their men are listed (" + SupplyMade.Wrong(wrong) + ")");
            }

            private void TheSameAgain()
            {
                Check(_twice.Count == 0, Pile + ": the same question asked again gets the same answer, in all " + _questions + " cases above (" + SupplyMade.Wrong(_twice) + ")");
                Check(_touched.Count == 0, Pile + ": asking changes neither the formations nor their men, in none of them (" + _touched.Count + " times)");
            }
        }

        // ---------- the switch ----------

        /// <summary>battle.txt as it was read: every setting by the name of its field, for what the field of a setting is called the contract doesn't say.</summary>
        private sealed class SupplyFile
        {
            public Dictionary<string, object> All;
            public string Problem, Written;
            public Func<BattleKind, string> StaysOut;

            internal static SupplyFile Of(BattleOptions o) => new SupplyFile
            {
                All = typeof(BattleOptions).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Where(f => f.Name != "Problem" && f.Name != "<Problem>k__BackingField").ToDictionary(f => f.Name, f => Plain(f.GetValue(o))),
                Problem = o.Problem, Written = o.Written(), StaysOut = o.StaysOut
            };
            private static object Plain(object v) => v is System.Collections.IEnumerable many && !(v is string) ? string.Join(",", many.Cast<object>()) : v;
            public bool Fine => string.IsNullOrWhiteSpace(Problem);
            public string[] Lines => Written.Replace("\r\n", "\n").Split('\n');
            public string[] Differ(SupplyFile o) => All.Keys.Where(n => !Equals(All[n], o.All[n])).ToArray();
            public string Say(SupplyFile from) => string.Join(", ", Differ(from).Select(n => n + " " + Convert.ToString(from.All[n], CultureInfo.InvariantCulture) + " -> " + Convert.ToString(All[n], CultureInfo.InvariantCulture)).DefaultIfEmpty("nothing is different")) + "; " + (Fine ? "no problem named" : Problem);
        }

        /// <summary>battle_supplies in battle.txt (contract 9, battle-shaped.supplies-switch), read as every other setting of that file (contract battle-loading).</summary>
        private sealed class SupplySwitchBench
        {
            private const string Its = "battle_supplies", Id = "battle-shaped.supplies-switch", Read1 = "contract battle-loading, settings";
            private static readonly BattleKind[] Kinds = { BattleKind.Field, BattleKind.Storm, BattleKind.Ambush, BattleKind.Hideout, BattleKind.Sea, BattleKind.LordsHall };
            private string _field;

            private static SupplyFile Read(params string[] lines) => SupplyMade.AskFile(lines);
            private bool On(SupplyFile o) => o.All[_field] is bool b && b;

            public void Run()
            {
                SupplyMade.Part("the switch", Found);
                if (_field == null) return;   // the line changes nothing I could look at: said there
                foreach (Action part in new Action[] { AtFirst, ItsOwn, Words, OddWords, OddLines, WrittenAndRead, ByHand, OlderFile }) SupplyMade.Part("the switch", part);
            }

            private void Found()
            {
                SupplyFile off = Read(Its + " = off"), none = Read();
                string[] d = off.Differ(none);
                if (d.Length == 1 && none.All[d[0]] is bool) _field = d[0];
                Check(d.Length == 1 && Equals(none.All[d[0]], true) && Equals(off.All[d[0]], false) && off.Fine, Id + ": " + Its + " = off switches stones and barrels off and changes nothing else; from the start they are on (" + off.Say(none) + ")");
            }

            private void AtFirst()
            {
                foreach (var (what, o) in new[] { ("settings nobody has read yet", SupplyMade.AskNew()), ("no lines at all", SupplyMade.AskFile(null)), ("an empty file", Read()), ("one of blank lines", Read("", "  ", "\t")), ("one that turns the agent and sieges on", Read("battle_agent = on", "battle_sieges = on")) })
                    Check(On(o) && o.Fine, Id + ": " + what + ": stones and barrels are on, for they work everywhere and by themselves (" + o.Say(Read()) + ")");
                SupplyFile said = Read(Its + " = on");
                Check(said.Fine && said.Differ(Read()).Length == 0, "contract 9: " + Its + " = on, as it is at first, changes nothing (" + said.Say(Read()) + ")");
                SupplyFile off = Read(Its + " = off", "battle_agent = on");
                Check(Kinds.All(k => off.StaysOut(k) == Read("battle_agent = on").StaysOut(k)), "battle-safety.off: the switch has no say in which battles the agent joins (" + string.Join(", ", Kinds.Where(k => off.StaysOut(k) == null)) + ")");
            }

            /// <summary>Stones and barrels have a switch of their own: neither the drawing's nor scatter's touches it, nor the other way round.</summary>
            private void ItsOwn()
            {
                foreach (string other in new[] { "battle_shaped = off", "battle_scatter = off", "scatter_reach = 55", "battle_agent = on", "battle_sieges = on", "battle_orders = off", "battle_lieutenant = orders" })
                {
                    SupplyFile alone = Read(other), both = Read(other, Its + " = off");
                    Check(On(alone), Id + ": " + other + " leaves stones and barrels on (" + alone.Say(Read()) + ")");
                    Check(!On(both) && both.Differ(alone).SequenceEqual(new[] { _field }), Id + ": " + other + " and " + Its + " = off: each does its own (" + both.Say(alone) + ")");
                }
            }

            private static void InCultures(Action<string> part)
            {
                CultureInfo was = CultureInfo.CurrentCulture;
                foreach (string culture in new[] { "en-US", "tr-TR", "de-DE", "ar-SA" })
                    try { CultureInfo.CurrentCulture = new CultureInfo(culture); part(culture); }
                    finally { CultureInfo.CurrentCulture = was; }
            }

            private void Words() => InCultures(culture =>
            {
                var wrong = new List<string>();
                SupplyFile agent = Read("battle_agent = on");
                foreach (string off in new[] { "off", "off ", "OFF", "Off", "\toff\t", "oFF" })
                    foreach (string line in new[] { Its + " = " + off, Its + "=" + off, "  " + Its + "   =   " + off, Its.ToUpperInvariant() + " = " + off, "Battle_Supplies = " + off })
                    { SupplyFile o = Read("battle_agent = on", line); if (On(o) || !o.Fine || o.Differ(agent).Length != 1) wrong.Add("[" + line.Replace("\t", "<tab>") + "]: " + o.Say(agent)); }
                foreach (string on in new[] { "on", "ON", "On ", "\ton" }) { SupplyFile o = Read(Its + " = off", Its + " = " + on); if (!On(o) || !o.Fine) wrong.Add("off, further down [" + on.Replace("\t", "<tab>") + "]: " + o.Say(Read())); }
                Check(wrong.Count == 0, Read1 + ": in capitals, with spaces round it and with none, " + Its + " is read as what it says, " + culture + " (" + SupplyMade.Wrong(wrong) + ")");
            });

            private void OddWords()
            {
                var wrong = new List<string>();
                SupplyFile agent = Read("battle_agent = on");
                foreach (string word in new[] { "of", "offf", "onn", "o n", "", "maybe", "not off", "off?", "off on", "on off", "=", "= off", "2", "-1", "nope", "none", "40", "\u043eff" })
                {
                    SupplyFile o = Read(Its + " = " + word, "battle_agent = on");
                    if (On(o) && !o.Fine && o.Problem.Contains(Its) && o.Differ(agent).Length == 0) continue;
                    wrong.Add("[" + word + "]: " + o.Say(agent));
                }
                Check(wrong.Count == 0, Read1 + ": a word for " + Its + " that is neither on nor off: it stays on, is named, and the lines after it count (" + SupplyMade.Wrong(wrong) + ")");
            }

            private void OddLines()
            {
                foreach (string line in new[] { "# battle_supplies = off", "#battle_supplies = off", "battle_supply = off", "battle_suppliess = off", "supplies = off", "xbattle_supplies = off", "battle supplies = off", "battle_supplies" })
                { SupplyFile o = Read(line); Check(On(o), Read1 + ": the line [" + line + "] doesn't switch them off (" + o.Say(Read()) + ")"); }
                foreach (string line in new[] { "battle_supply = off", "battle_stones = off", "battle_barrels = off", "stones_near = 40", "barrels_near = 60" })
                { SupplyFile o = Read(line); Check(!o.Fine && o.Problem.Contains(line.Split(' ')[0]) && o.Differ(Read()).Length == 0, "contract 9: stones and barrels have the one switch, their distances are fixed: " + line.Split(' ')[0] + " is a setting nobody knows, and is named (" + o.Say(Read()) + ")"); }
                SupplyFile twice = Read(Its + " = on", "battle_agent = on", Its + " = off");
                Check(!On(twice), Read1 + ": said twice, the later line counts (" + twice.Say(Read("battle_agent = on")) + ")");
            }

            private void WrittenAndRead() => InCultures(culture =>
            {
                var wrong = new List<string>();
                foreach (string mine in new[] { "on", "off" })
                    foreach (string shaped in new[] { "on", "off" })
                        foreach (string reach in new[] { "80", "137.5" })
                        {
                            SupplyFile o = Read(Its + " = " + mine, "battle_shaped = " + shaped, "scatter_reach = " + reach, "battle_least_gap = 12.5"), back = Read(o.Lines);
                            if (back.Differ(o).Length > 0 || !back.Fine || On(back) != (mine == "on")) wrong.Add(mine + ", shaped " + shaped + ", reach " + reach + ": " + back.Say(o));
                        }
                Check(wrong.Count == 0, Read1 + ": " + Its + " set, written and read back is as it was, and so is the rest, " + culture + " (" + SupplyMade.Wrong(wrong) + ")");
            });

            private void ByHand()
            {
                string[] file = Read().Lines, mine = file.ToArray();
                int[] at = Enumerable.Range(0, file.Length).Where(i => file[i].Split('=')[0].Trim() == Its).ToArray();
                if (at.Length == 1) mine[at[0]] = Its + " = off";
                SupplyFile o = Read(mine);
                Check(at.Length == 1 && o.Differ(Read()).SequenceEqual(new[] { _field }) && o.Fine, Read1 + ": the file as written has one line for " + Its + ", and changed there by hand it counts (" + at.Length + " lines; " + o.Say(Read()) + ")");
            }

            /// <summary>The file as an earlier version left it: it knows nothing of the switch.</summary>
            private void OlderFile()
            {
                string[] file = Read("battle_agent = on", "battle_shaped = off").Lines, older = file.Where(l => !l.Contains(Its)).ToArray();
                SupplyFile o = Read(older), same = Read("battle_agent = on", "battle_shaped = off");
                Check(older.Length < file.Length && On(o) && o.Fine && o.Differ(same).Length == 0, "contract 9: a file from before that has no line for it: stones and barrels are on, and nothing is named (" + o.Say(same) + ")");
            }
        }
    }
}
