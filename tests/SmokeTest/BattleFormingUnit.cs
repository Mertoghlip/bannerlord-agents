using System;
using System.Collections.Generic;
using System.Linq;
using BannerlordAgents.Battle;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// The unit battle-forming, the part without game types (ontology/contracts/battle-forming.md): which men go when the agent moves men out of a formation. Written from the entries and the
        /// contract alone; each check begins with the id of the entry it tests.
        /// </summary>
        private static void BattleFormingUnitTests()
        {
            var bench = new BattleFormingBench();
            foreach (Action part in new Action[] { bench.Kinds, bench.HowMany, bench.WhoFirst, bench.WhoStays, bench.ByChance })
            {
                try { part(); }
                catch (Exception e) { Check(false, "contract: " + part.Method.Name + " ran to its end without an exception (" + e.GetType().Name + ": " + e.Message + ")"); }
            }
        }

        private sealed class BattleFormingBench
        {
            /// <summary>A man with a name, so that a check can say who went.</summary>
            private sealed class Man { public string Name; public BattleMan Is; public override string ToString() => Name; }

            private static Man M(string name, int rank = 0, int tier = 1, string has = "", bool stays = false) => new Man
            {
                Name = name, Is = new BattleMan { Rank = rank, Tier = tier, Stays = stays, Shield = has.Contains("shield"), Spear = has.Contains("spear"), Javelins = has.Contains("javelins"), Bow = has.Contains("bow"), Mounted = has.Contains("mounted") }
            };

            private static List<Man> Go(IReadOnlyList<Man> men, int? many = null, string kinds = null, bool? best = null) =>
                BattleForming.Choose(men, m => m.Is, new BattleMove { From = "infantry", To = "left wing", Men = many, Kind = kinds == null ? null : kinds.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(k => k.Trim()).ToList(), Best = best });

            private static string Who(IEnumerable<Man> men) => men == null ? "null" : men.Any() ? string.Join(", ", men.Take(12)) + (men.Count() > 12 ? " and " + (men.Count() - 12) + " more" : "") : "nobody";
            private static bool Are(IEnumerable<Man> men, params string[] names) => men != null && men.Select(m => m.Name).OrderBy(n => n, StringComparer.Ordinal).SequenceEqual(names.OrderBy(n => n, StringComparer.Ordinal));

            public void Kinds()
            {
                BattleMan Is(string has) => M("x", 0, 1, has).Is;
                foreach (string kind in new[] { "shield", "spear", "javelins", "bow", "mounted" })
                    Check(BattleForming.Fits(Is(kind), new[] { kind }) && !BattleForming.Fits(Is(""), new[] { kind }) && !BattleForming.Fits(Is(string.Join(" ", new[] { "shield", "spear", "javelins", "bow", "mounted" }.Where(k => k != kind))), new[] { kind }), "battle-forming.which-men: \"" + kind + "\": a man who has it fits, one without it doesn't, whatever else he has");
                Check(BattleForming.Fits(Is("shield"), new[] { "foot" }) && !BattleForming.Fits(Is("shield mounted"), new[] { "foot" }), "battle-forming.which-men: \"foot\" is a man who isn't mounted");
                Check(BattleForming.Fits(Is(""), null) && BattleForming.Fits(Is("mounted"), new string[0]), "contract: without a kind every man fits");
                Check(BattleForming.Fits(Is("shield spear"), new[] { "shield", "spear" }) && !BattleForming.Fits(Is("shield"), new[] { "shield", "spear" }) && !BattleForming.Fits(Is("spear"), new[] { "shield", "spear" }) && !BattleForming.Fits(Is("mounted"), new[] { "mounted", "foot" }), "battle-forming.which-men: of several kinds a man must fit them all");
                Man[] men = { M("a", 0, 1, "shield"), M("b", 1, 1, "shield spear"), M("c", 2, 1, "spear"), M("d", 3, 1, "shield spear mounted"), M("e", 4) };
                Check(Are(Go(men, null, "shield, spear"), "b", "d") && Are(Go(men, null, "shield, spear, foot"), "b") && Are(Go(men, 5, "shield"), "a", "b", "d"), "battle-forming.which-men: only the men of that kind go (" + Who(Go(men, null, "shield, spear")) + ")");
            }

            public void HowMany()
            {
                Man[] men = Enumerable.Range(0, 10).Select(i => M("m" + i, i, 1, i < 4 ? "bow" : "shield")).ToArray();
                Check(Go(men).Count == 10, "contract, men: without a number all go (" + Go(men).Count + ")");
                Check(Go(men, 3).Count == 3 && Go(men, 10).Count == 10 && Go(men, 1).Count == 1, "battle-forming.which-men: as many as it asked for");
                Check(Go(men, 25).Count == 10 && Go(men, 9, "bow").Count == 4, "battle-forming.only-that-kind: fewer than it asked for are there: only those go (" + Go(men, 25).Count + ", " + Go(men, 9, "bow").Count + ")");
                Check(Go(men, 5, "mounted") != null && Go(men, 5, "mounted").Count == 0 && Go(new Man[0], 5).Count == 0 && Go(new Man[0]).Count == 0, "battle-forming.only-that-kind: none of that kind is there, or nobody at all: nobody goes");
                Check(Go(men, 6).Distinct().Count() == 6, "contract: nobody goes twice");
            }

            public void WhoFirst()
            {
                Man[] men = { M("front", 0, 5), M("second", 1, 1), M("third", 2, 7), M("fourth", 3, 0), M("rear", 4, 3) };
                List<Man> rear = Go(men, 2), best = Go(men, 2, null, true), least = Go(men, 2, null, false);
                Check(Who(rear) == "rear, fourth", "battle-forming.who-first: those from the rear ranks go first (" + Who(rear) + ")");
                Check(Who(best) == "third, front", "battle-forming.who-first: asked for the best trained, those go first, wherever they stand (" + Who(best) + ")");
                Check(Who(least) == "fourth, second", "battle-forming.who-first: asked for the least trained, those go first (" + Who(least) + ")");
                Check(Who(Go(men)) == "rear, fourth, third, second, front", "contract: the men come in the order in which they go, also when all go (" + Who(Go(men)) + ")");
                Man[] mixed = { M("a", 0, 9, "bow"), M("b", 5, 1), M("c", 4, 2, "bow"), M("d", 1, 6, "bow") };
                Check(Who(Go(mixed, 2, "bow")) == "c, d" && Who(Go(mixed, 2, "bow", true)) == "a, d", "battle-forming.who-first: first the kind, then the order among those who fit (" + Who(Go(mixed, 2, "bow")) + "; " + Who(Go(mixed, 2, "bow", true)) + ")");
            }

            public void WhoStays()
            {
                Man[] men = { M("captain", 3, 7, "shield", true), M("a", 0, 1, "shield"), M("b", 1, 2, "shield"), M("c", 2, 3, "shield") };
                Check(Are(Go(men, 2), "c", "b") && Are(Go(men, 2, null, true), "c", "b"), "battle-forming.captain-stays: he stands in the last rank and is the best trained, and stays all the same (" + Who(Go(men, 2)) + "; " + Who(Go(men, 2, null, true)) + ")");
                Check(Are(Go(men, 3), "a", "b", "c"), "battle-forming.captain-stays: all but one go: he is the one (" + Who(Go(men, 3)) + ")");
                Check(Go(men).Count == 4 && Go(men, 4).Count == 4 && Go(men, 50).Count == 4, "battle-forming.captain-stays: when all go he goes with them, whether no number is given, theirs, or more (" + Go(men).Count + ", " + Go(men, 4).Count + ", " + Go(men, 50).Count + ")");
                Check(Go(men, null, "shield").Count == 4, "battle-forming.captain-stays: all go too when every man of the formation is of the kind asked for (" + Who(Go(men, null, "shield")) + ")");
                Man[] odd = men.Concat(new[] { M("d", 4, 1, "bow") }).ToArray();
                Check(Are(Go(odd, null, "shield"), "a", "b", "c") && Are(Go(odd, 50, "shield"), "a", "b", "c"), "battle-forming.captain-stays: one man isn't of that kind, so not all go, and he stays though he fits (" + Who(Go(odd, null, "shield")) + ")");
                Man[] two = { M("captain", 0, 7, "", true), M("general", 1, 7, "", true), M("a", 2), M("b", 3) };
                Check(Are(Go(two, 3), "a", "b") && Go(two, 4).Count == 4, "contract: captain and general both stay unless all go: of three asked for two go (" + Who(Go(two, 3)) + ")");
                Man[] alone = { M("captain", 0, 7, "bow", true) };
                Check(Go(alone).Count == 1 && Go(alone, 1).Count == 1 && Go(alone, 1, "shield").Count == 0, "battle-forming.captain-stays: he is the formation's only man: then all go when he goes");
            }

            /// <summary>Formations by chance, against what the entries say.</summary>
            public void ByChance()
            {
                var dice = new Random(4711);
                string[] kinds = { "shield", "spear", "javelins", "bow", "mounted" };
                string wrong = null;
                for (int run = 0; run < 600 && wrong == null; run++)
                {
                    Man[] men = Enumerable.Range(0, 1 + dice.Next(40)).Select(i => M("m" + i, dice.Next(8), dice.Next(8), string.Join(" ", kinds.Where(k => dice.Next(2) == 0)), dice.Next(12) == 0)).ToArray();
                    int? many = dice.Next(4) == 0 ? (int?)null : 1 + dice.Next(50);
                    string asked = dice.Next(3) == 0 ? null : string.Join(", ", kinds.Where(k => dice.Next(4) == 0));
                    bool? best = dice.Next(3) == 0 ? (bool?)null : dice.Next(2) == 0;
                    bool Fits(Man m) => (asked ?? "").Split(new[] { ", " }, StringSplitOptions.RemoveEmptyEntries).All(k => k == "shield" ? m.Is.Shield : k == "spear" ? m.Is.Spear : k == "javelins" ? m.Is.Javelins : k == "bow" ? m.Is.Bow : m.Is.Mounted);
                    int Order(Man m) => best == null ? -m.Is.Rank : best.Value ? -m.Is.Tier : m.Is.Tier;
                    bool all = men.All(Fits) && (many == null || many >= men.Length);
                    List<Man> may = men.Where(m => Fits(m) && (all || !m.Is.Stays)).ToList(), went = Go(men, many, asked, best);
                    int should = Math.Min(many ?? int.MaxValue, may.Count);
                    string say = men.Length + " men, " + (many?.ToString() ?? "all") + " asked for, " + (string.IsNullOrEmpty(asked) ? "any kind" : asked) + ", best " + best;
                    if (went.Count != should || went.Distinct().Count() != went.Count || went.Any(m => !may.Contains(m))) wrong = say + ": " + went.Count + " went and not " + should + ", or some who may not";
                    else if (!went.Select(Order).SequenceEqual(may.Select(Order).OrderBy(x => x).Take(should))) wrong = say + ": not in the order asked for";
                }
                Check(wrong == null, "battle-forming.who-first: 600 formations and moves by chance: as many as can go, only those who may, in the order asked for (" + (wrong ?? "each time") + ")");
                Man[] big = Enumerable.Range(0, 2000).Select(i => M("m" + i, i / 100, i % 8)).ToArray();
                Go(big, 900);
                var watch = System.Diagnostics.Stopwatch.StartNew();
                for (int i = 0; i < 20; i++) Go(big, 900, null, true);
                double each = watch.Elapsed.TotalMilliseconds / 20;
                Check(each < 20, "battle-forming.frame-time: choosing 900 of 2,000 men takes far less than a frame may (" + each.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " ms)");
            }
        }
    }
}
