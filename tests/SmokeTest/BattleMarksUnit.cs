using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using BannerlordAgents.Battle;
using Newtonsoft.Json.Linq;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// The unit battle-marks, as far as it needs no game (ontology/contracts/battle-lieutenant.md, section 7): which of the places a tool has found are marked on the field, with what beside them, and when the marks go.
        /// Written from the entries and the contract alone; each check begins with the id of the entry it tests, or with "contract".
        /// </summary>
        private static void BattleMarksUnitTests()
        {
            CultureInfo was = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("de-DE");
                var bench = new BattleMarksBench();
                foreach (Action part in new Action[] { bench.NothingAtFirst, bench.Found, bench.Numbers, bench.Refused, bench.FirstLook, bench.MineBesideThem, bench.NewOnesReplace, bench.ByName, bench.Go, bench.Most, bench.Flags, bench.FarFlags, bench.VersionTells, bench.OddOnes, bench.Lines, bench.MostLines })
                {
                    try { part(); }
                    catch (Exception e) { Check(false, "contract: " + part.Method.Name + " ran to its end without an exception (" + e.GetType().Name + ": " + e.Message + " " + (e.StackTrace ?? "").Split('\n').FirstOrDefault()?.Trim() + ")"); }
                }
            }
            finally { CultureInfo.CurrentCulture = was; }
        }

        private sealed class BattleMarksBench
        {
            private static string Text(IEnumerable<string> lines) => lines == null ? "null" : lines.Any() ? string.Join(" / ", lines) : "nothing";
            private static bool Near(double[] a, double[] b) => a != null && b != null && a.Length >= 2 && b.Length >= 2 && Math.Abs(a[0] - b[0]) < 0.01 && Math.Abs(a[1] - b[1]) < 0.01;
            private static bool Number(string text, double n) => text != null && Regex.Matches(text, @"(?<![\w.,])-?\d+([.,]\d+)?").Cast<Match>().Any(m => Math.Abs(double.Parse(m.Value.Replace(',', '.'), CultureInfo.InvariantCulture) - n) < 0.06);
            /// <summary>So many of so many, said so or in a hundred.</summary>
            private static bool Part(string text, int part, int of) => Number(text, part) && Number(text, of) || Regex.IsMatch(text ?? "", @"(?<!\d)" + Math.Round(100.0 * part / of) + @" ?%");
            private static string Shown(BattleMarkBook b) => Text(b.Shown.Select(m => m.Name ?? "refused (" + m.No + ")"));

            /// <summary>A question for spots as the module gets it: so many places, each with six stands round it.</summary>
            private static SpotQuestion Ask(string find, int places, bool keep = true, double from = 100, bool one = false, int stands = 6, int room = 72) => SpotQuestion.Read(new JObject
            {
                ["id"] = "a1", ["what"] = "spots", ["for"] = "archers", ["men"] = 80, ["one"] = one, ["find"] = find, ["keep"] = keep, ["see"] = new JArray(new JObject { ["name"] = "their infantry" }), ["hidden"] = new JArray(new JObject { ["name"] = "their archers" }),
                ["try"] = new JArray(Enumerable.Range(0, places).Select(i => new JObject
                {
                    ["at"] = new JArray(from + 30 * i, 200, 5), ["face"] = new JArray(0, 1), ["width"] = 46, ["room"] = room,
                    ["stands"] = new JArray(Enumerable.Range(0, stands).Select(k => new JArray(from + 30 * i + k, 200 - k, 5)))
                }))
            });

            private static SpotRow Row(string name, int i, double from = 100) => new SpotRow
            {
                Name = name, At = new[] { from + 30 * i, 200.0, 5 }, Way = 140.2,
                See = new List<SpotSeen> { new SpotSeen { Lines = 48, Free = 41, InRange = 37, Near = 72, Far = 118, Above = 14.2 } }, Hidden = new List<SpotSeen> { new SpotSeen { Lines = 47, Free = 6, InRange = 4, Near = 90, Far = 130, Above = 3 } },
                Front = new List<double[]> { new[] { 2.5, -0.3, 0, 1 } }
            };
            private static SpotRow No(string why, int i, double from = 100) => new SpotRow { No = why, At = new[] { from + 30 * i, 200.0, 5 } };

            /// <summary>So many spots named one after the other, all from one question.</summary>
            private static BattleMarkBook With(string find, int spots, int refused = 0, int first = 1)
            {
                var b = new BattleMarkBook();
                Add(b, find, spots, refused, first);
                return b;
            }
            private static void Add(BattleMarkBook b, string find, int spots, int refused = 0, int first = 1, double from = 100) =>
                b.Looked(Ask(find, spots + refused, true, from), Enumerable.Range(0, spots).Select(i => Row("spot " + (first + i), i, from)).Concat(Enumerable.Range(spots, refused).Select(i => No("no way there", i, from))).ToList());

            public void NothingAtFirst()
            {
                var b = new BattleMarkBook();
                Check(b.Shown != null && b.Shown.Count == 0 && b.Flags().Count == 0 && b.By("spot 1") == null, "battle-lieutenant.marks: at first nothing is marked");
                Check(!b.ShowFound("k1", false) && b.Shown.Count == 0, "contract, marks: a question nobody asked has nothing to mark");
                Add(b, "k1", 3);
                Check(b.Shown.Count == 0 && b.By("spot 2") != null, "battle-lieutenant.marks: what was found is known by its name, and marked only when it is shown (" + Shown(b) + ")");
            }

            public void Found()
            {
                BattleMarkBook b = With("k1", 3);
                bool any = b.ShowFound("k1", false);
                Check(any && b.Shown.Select(m => m.Name).SequenceEqual(new[] { "spot 1", "spot 2", "spot 3" }), "battle-lieutenant.marks: three spots are found for me, and each is marked under its name (" + Shown(b) + ")");
                MyMark two = b.By("spot 2");
                Check(two != null && Near(two.At, new[] { 130.0, 200 }) && two.Face != null && Math.Abs(two.Face[1] - 1) < 0.01 && two.Width == 46 && two.No == null, "battle-lieutenant.marks: where it is, which way and how wide the men would stand (" + (two == null ? "no mark" : string.Join(", ", two.At.Select(x => x.ToString(CultureInfo.InvariantCulture))) + "; " + two.Width) + ")");
                Check(two?.Stands != null && two.Stands.Count > 0 && two.Stands.All(s => s[0] > 129 && s[0] < 137), "battle-lieutenant.marks: and where some of them would stand (" + (two?.Stands?.Count ?? 0) + ")");
                Check(!b.ShowFound("k9", false), "contract, marks: another question's name marks nothing");
            }

            /// <summary>The numbers at a mark are the tool's own.</summary>
            public void Numbers()
            {
                BattleMarkBook b = With("k1", 1);
                b.ShowFound("k1", false);
                string board = Text(b.By("spot 1")?.Lines);
                Check(Number(board, 14) || Number(board, 14.2), "battle-lieutenant.marks: its numbers beside it: 14 m higher than the target (" + board + ")");
                Check(Part(board, 41, 48) && Part(board, 37, 48), "battle-lieutenant.marks: 41 of 48 lines to the target are free, 37 of them in reach, as numbers or in a hundred (" + board + ")");
                Check(Part(board, 6, 47), "battle-lieutenant.marks: the enemy it hides from sees it on 6 of 47 (" + board + ")");
                Check(Number(board, 72) && Number(board, 80), "battle-lieutenant.marks: 72 of the 80 men have room (" + board + ")");
                Check(Number(board, 140), "battle-lieutenant.marks: the way is 140 m (" + board + ")");
                Check(!string.IsNullOrWhiteSpace(b.By("spot 1")?.Short) && b.By("spot 1").Short.Length <= 60, "contract, marks: a short line for while I look at another one (" + b.By("spot 1")?.Short + ")");
                // a way that can't be told, nobody to hide from, nothing to shoot
                b = new BattleMarkBook();
                SpotRow bare = Row("spot 1", 0);
                bare.Way = null; bare.Hidden = new List<SpotSeen>(); bare.See[0].InRange = -1;
                b.Looked(Ask("k1", 1), new List<SpotRow> { bare });
                b.ShowFound("k1", false);
                board = Text(b.By("spot 1")?.Lines) + " " + b.By("spot 1")?.Short;
                Check(b.Shown.Count == 1 && !board.Contains("-") && !Part(board, 6, 47) && !Part(board, 37, 48), "battle-lieutenant.marks: what isn't known is left out, never a made-up number (" + board + ")");
            }

            public void Refused()
            {
                var b = new BattleMarkBook();
                b.Looked(Ask("k1", 4), new List<SpotRow> { No("no way there", 0), Row("spot 1", 1), No("room for 12 of 80", 2), No("the target can't be seen", 3) });
                bool any = b.ShowFound("k1", false);
                List<MyMark> no = b.Shown.Where(m => m.No != null).ToList();
                Check(any && no.Count == 3 && no.All(m => m.Name == null) && no.Select(m => m.No).OrderBy(x => x).SequenceEqual(new[] { "no way there", "room for 12 of 80", "the target can't be seen" }) && b.Shown.Count(m => m.Name == "spot 1") == 1,
                      "battle-lieutenant.marks-refused: places that were refused are marked too, each with its reason (" + Shown(b) + ")");
                Check(no.All(m => m.At != null) && Near(no.First(m => m.No.StartsWith("room")).At, new[] { 160.0, 200 }), "battle-lieutenant.marks-refused: each where it lies");
                b = new BattleMarkBook();
                b.Looked(Ask("k1", 2), new List<SpotRow> { No("no way there", 0), No("in the water", 1) });
                Check(b.ShowFound("k1", false) && b.Shown.Count == 2, "battle-lieutenant.marks-refused: and also when nothing else was found (" + Shown(b) + ")");
            }

            /// <summary>The room looks twice: at many places first, and then at the best ones, which get names.</summary>
            public void FirstLook()
            {
                var b = new BattleMarkBook();
                b.Looked(Ask("k1", 3, false, room: 80), new List<SpotRow> { Row(null, 0), No("no way there", 1), Row(null, 2) });
                b.Looked(Ask("k1", 1, room: 80), new List<SpotRow> { Row("spot 1", 0) });
                b.ShowFound("k1", false);
                Check(b.Shown.Count(m => m.Name == "spot 1") == 1 && b.Shown.Count(m => m.No == "no way there") == 1 && b.Shown.Count == 2, "contract, marks: a first look only says what was refused; the spots are those with names (" + Shown(b) + ")");
                // room for some of them only, and still the best there is
                b = new BattleMarkBook();
                b.Looked(Ask("k1", 2, false), new List<SpotRow> { Row(null, 0), No("no way there", 1) });
                b.Looked(Ask("k1", 1), new List<SpotRow> { Row("spot 1", 0) });
                b.ShowFound("k1", false);
                Check(b.Shown.Count(m => m.Name == "spot 1") == 1 && !b.Shown.Any(m => m.No != null && Near(m.At, new[] { 100.0, 200 })), "battle-lieutenant.marks-refused: a place that became a spot isn't marked as refused as well, on the same ground (" + Shown(b) + ")");
            }

            public void MineBesideThem()
            {
                BattleMarkBook b = With("k1", 2);
                b.ShowFound("k1", false);
                b.Looked(Ask("k2", 1, true, 900, one: true), new List<SpotRow> { Row("spot 3", 0, 900) });
                bool any = b.ShowFound("k2", true);
                Check(any && b.Shown.Select(m => m.Name).OrderBy(x => x).SequenceEqual(new[] { "spot 1", "spot 2", "spot 3" }), "battle-lieutenant.marks-mine: a place I point at is marked beside the others (" + Shown(b) + ")");
                b.Looked(Ask("k3", 1, true, 950, one: true), new List<SpotRow> { No("in the water", 0, 950) });
                b.ShowFound("k3", true);
                Check(b.Shown.Count == 4 && b.Shown.Any(m => m.No == "in the water"), "battle-lieutenant.marks-mine: also when nobody can stand there, and it says so (" + Shown(b) + ")");
            }

            public void NewOnesReplace()
            {
                BattleMarkBook b = With("k1", 3, 1);
                b.ShowFound("k1", false);
                Add(b, "k2", 2, 0, 4, 600);
                b.ShowFound("k2", false);
                Check(b.Shown.Select(m => m.Name).SequenceEqual(new[] { "spot 4", "spot 5" }), "battle-lieutenant.marks-go: something new is asked: the old marks go, the refused ones too (" + Shown(b) + ")");
                Check(b.By("spot 2") != null, "contract, marks: a spot is still known by its name when its mark is gone");
            }

            /// <summary>What an answer of my lieutenant's wants marked.</summary>
            public void ByName()
            {
                BattleMarkBook b = With(null, 5);   // its own question, not one of mine
                b.Show(new[] { "spot 2", " Spot 4 " });
                Check(b.Shown.Select(m => m.Name).SequenceEqual(new[] { "spot 2", "spot 4" }), "battle-lieutenant.marks: the lieutenant shows two spots of its own question (" + Shown(b) + ")");
                b.Show(new[] { "spot 5", "spot 99", null, "the hill" });
                Check(b.Shown.Select(m => m.Name).SequenceEqual(new[] { "spot 5" }), "battle-lieutenant.marks: names nobody knows are passed over (" + Shown(b) + ")");
                b.Show(new[] { "spot 1", "spot 1" });
                Check(b.Shown.Count == 1, "battle-lieutenant.marks: one named twice is marked once (" + Shown(b) + ")");
                b.Show(new string[0]);
                Check(b.Shown.Count == 0, "battle-lieutenant.marks-go: it takes them away when I say so (" + Shown(b) + ")");
                b.Show(new[] { "spot 1" });
                b.Show(null);
                Check(b.Shown.Count <= 1, "contract, marks: no list at all throws nothing (" + Shown(b) + ")");
            }

            public void Go()
            {
                BattleMarkBook b = With("k1", 3, 2);
                b.ShowFound("k1", false);
                b.Clear();
                Check(b.Shown.Count == 0 && b.Flags().Count == 0, "battle-lieutenant.marks-go: cleared, nothing is left on the field, not one small flag (" + Shown(b) + "; " + b.Flags().Count + " flags)");
                b.Clear();
                Check(b.Shown.Count == 0, "battle-lieutenant.marks-go: cleared twice does no harm");
            }

            public void Most()
            {
                Check(BattleMarkBook.SpotsMost == 8 && BattleMarkBook.RefusedMost == 12 && BattleMarkBook.FlagsMost == 96, "battle-lieutenant.spots-most: 8 spots, 12 refused places and 96 small flags at most (" + BattleMarkBook.SpotsMost + ", " + BattleMarkBook.RefusedMost + ", " + BattleMarkBook.FlagsMost + ")");
                Check(BattleMarkBook.SightsMost == 12, "battle-lieutenant.lines-most: 12 sight lines at once (" + BattleMarkBook.SightsMost + ")");
                BattleMarkBook b = With("k1", 20, 30);
                b.ShowFound("k1", false);
                int spots = b.Shown.Count(m => m.No == null), refused = b.Shown.Count(m => m.No != null);
                Check(spots == 8 && b.Shown.Where(m => m.No == null).Select(m => m.Name).SequenceEqual(Enumerable.Range(1, 8).Select(i => "spot " + i)), "battle-lieutenant.spots-most: of twenty spots the first eight, the best, are marked (" + spots + ")");
                Check(refused == 12, "battle-lieutenant.refused-most: and of thirty refused places twelve (" + refused + ")");
                for (int i = 0; i < 10; i++)
                {
                    b.Looked(Ask("m" + i, 1, true, 5000 + 40 * i, one: true), new List<SpotRow> { Row("spot " + (30 + i), 0, 5000 + 40 * i) });
                    b.ShowFound("m" + i, true);
                }
                Check(b.Shown.Count(m => m.No == null) <= 8 && b.Shown.Any(m => m.Name == "spot 39"), "battle-lieutenant.spots-most: places I point at one after the other don't pile up beyond that, and the newest is always among them (" + Shown(b) + ")");
                b.Show(Enumerable.Range(1, 20).Select(i => "spot " + i));
                Check(b.Shown.Count(m => m.No == null) == 8, "battle-lieutenant.spots-most: nor does the lieutenant mark more (" + b.Shown.Count + ")");
            }

            public void Flags()
            {
                var b = new BattleMarkBook();
                b.Looked(Ask("k1", 8, true, 100, false, 12), Enumerable.Range(0, 8).Select(i => Row("spot " + (i + 1), i)).ToList());
                b.ShowFound("k1", false);
                List<double[]> f = b.Flags();
                Check(f.Count > 0 && f.Count <= 96 && Enumerable.Range(0, 8).All(i => f.Any(p => p[0] >= 100 + 30 * i && p[0] < 115 + 30 * i)), "battle-lieutenant.flags-most: eight spots with twelve stands each: every spot has some of the small flags, 96 at most (" + f.Count + ")");
                BattleMarkBook r = With("k1", 1, 3);
                r.ShowFound("k1", false);
                Check(r.Flags().All(p => p[0] < 120), "battle-lieutenant.marks: nobody would stand at a refused place, so no small flags there (" + r.Flags().Count + ")");
            }

            public void FarFlags()
            {
                BattleMarkBook b = With("k1", 8);
                b.ShowFound("k1", false);
                b.Show(new[] { "spot 3" });
                Check(b.Flags().Count > 0 && b.Flags().All(p => p[0] >= 160 && p[0] < 175), "battle-lieutenant.marks: the small flags are those of the spots that are marked now (" + b.Flags().Count + ")");
            }

            /// <summary>The picture is drawn anew only when something has changed.</summary>
            public void VersionTells()
            {
                BattleMarkBook b = With("k1", 2);
                int v0 = b.Version;
                b.ShowFound("k1", false);
                int v1 = b.Version;
                List<MyMark> look = b.Shown; b.Flags(); b.By("spot 1");
                int still = b.Version;
                b.Clear();
                int v2 = b.Version;
                b.Show(new[] { "spot 1" });
                int v3 = b.Version;
                Check(v0 != v1 && v1 == still && v1 != v2 && v2 != v3 && new[] { v0, v1, v2, v3 }.Distinct().Count() == 4 && look != null, "contract, marks: Version is another one each time the marks change, and the same as long as they don't (" + v0 + ", " + v1 + ", " + still + ", " + v2 + ", " + v3 + ")");
            }

            public void OddOnes()
            {
                var b = new BattleMarkBook();
                b.Looked(Ask("k1", 2), null);
                b.Looked(null, new List<SpotRow>());
                b.Looked(Ask("k1", 1), new List<SpotRow> { Row("spot 1", 0), Row("spot 2", 1), null });   // more rows than places
                b.Looked(Ask("k1", 3), new List<SpotRow> { Row("spot 3", 0) });                            // fewer
                b.Looked(SpotQuestion.Read(new JObject()), new List<SpotRow> { Row("spot 4", 0) });
                b.ShowFound(null, false);
                b.ShowFound("k1", true);
                b.Flags();
                Check(b.By(null) == null && b.By("") == null, "contract, marks: questions and rows that don't fit together throw nothing (" + Shown(b) + ")");
            }

            /// <summary>Between two men and three of theirs, one of them behind a wall that stands at a quarter of the way.</summary>
            public void Lines()
            {
                var eyes = new List<double[]> { new[] { 0.0, 0, 10 }, new[] { 4.0, 0, 10 } };
                var breasts = new List<double[]> { new[] { 0.0, 100, 2 }, new[] { 4.0, 100, 2 }, new[] { 40.0, 100, 2 } };
                List<MySight> l = BattleMarkBook.Between(eyes, breasts, (from, to) => to[0] > 30 ? 0.25 : 1);
                Check(l != null && l.Count == 6 && l.All(s => eyes.Any(e => Near(e, s.From)) && breasts.Any(t => Near(t, s.To))), "battle-lieutenant.marks-lines: a line from each man's eyes to each of theirs (" + l?.Count + ")");
                Check(l.Count(s => s.Cut == null) == 4 && l.Where(s => s.Cut == null).All(s => s.To[0] < 30), "battle-lieutenant.marks-lines: a free one is drawn whole (" + l.Count(s => s.Cut == null) + ")");
                Check(l.Where(s => s.Cut != null).All(s => Math.Abs(s.Cut[0] - (s.From[0] + 0.25 * (s.To[0] - s.From[0]))) < 0.05 && Math.Abs(s.Cut[1] - 25) < 0.05 && Math.Abs(s.Cut[2] - 8) < 0.05), "battle-lieutenant.marks-lines: a cut one up to where something stands in its way, a quarter of it ("
                      + Text(l.Where(s => s.Cut != null).Select(s => string.Join(", ", s.Cut.Select(x => x.ToString("0.#", CultureInfo.InvariantCulture))))) + ")");
                l = BattleMarkBook.Between(eyes, breasts, (from, to) => 0);
                Check(l.Count == 6 && l.All(s => s.Cut != null && Near(s.Cut, s.From)), "battle-lieutenant.marks-lines: something right before their eyes cuts it there, and isn't taken for free");
            }

            public void MostLines()
            {
                var eyes = Enumerable.Range(0, 12).Select(i => new[] { i, 0.0, 10 }).ToList();
                var breasts = Enumerable.Range(0, 16).Select(i => new[] { 100.0 + i, 100, 2 }).ToList();
                int asked = 0;
                List<MySight> l = BattleMarkBook.Between(eyes, breasts, (from, to) => { asked++; return 1; });
                Check(l.Count > 0 && l.Count <= BattleMarkBook.SightsMost && asked <= BattleMarkBook.SightsMost, "battle-lieutenant.lines-most: of 192 lines at most that many are drawn, and no more are even asked of the game (" + l.Count + " drawn, " + asked + " asked)");
                Check(l.Select(s => s.From[0]).Distinct().Count() >= 4 && l.Select(s => s.To[0]).Distinct().Count() >= 4, "battle-lieutenant.marks-lines: spread over the men on both sides, not all from one (" + l.Select(s => s.From[0]).Distinct().Count() + " men, " + l.Select(s => s.To[0]).Distinct().Count() + " of theirs)");
                Check(BattleMarkBook.Between(new List<double[]>(), breasts, (f, t) => 1).Count == 0 && BattleMarkBook.Between(eyes, new List<double[]>(), (f, t) => 1).Count == 0, "contract, marks: with nobody on one side there is no line");
            }
        }
    }
}
