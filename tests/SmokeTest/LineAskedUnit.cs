using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using BannerlordAgents;
using BannerlordAgents.Battle;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;
using Path = System.IO.Path;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// The question for a line in the game (contract battle-lines, section 4; battle-lieutenant.line-asked and .line-named): an agent asks how many men would fit along a line, code answers in a file, and nobody moves.
        /// First how such a line is marked, which needs no game; then the way of a question through my lieutenant's side and through the enemy's agent, on the game's own types. Written from the entries and the contracts
        /// alone; each check begins with the id of the entry it tests, or with "contract".
        /// </summary>
        private static void LineAskedUnitTests(string root)
        {
            CultureInfo was = CultureInfo.CurrentCulture;
            if (GroupPieces.Has("the marks", "through my lieutenant", "through the enemy's agent")) try
            {
                CultureInfo.CurrentCulture = new CultureInfo("de-DE");
                var bench = new LineAskedBench();
                foreach (Action part in new Action[] { bench.Named, bench.Beside, bench.AsManyAsMayStand, bench.WithSpots, bench.TwoLines, bench.ByChance, bench.Odd, bench.Noticed })
                    try { bench.Group(part); }
                    catch (Exception e) { Check(false, "contract: " + part.Method.Name + " ran to its end without an exception (" + e.GetType().Name + ": " + e.Message + " " + (e.StackTrace ?? "").Split('\n').FirstOrDefault()?.Trim() + ")"); }
            }
            finally { CultureInfo.CurrentCulture = was; }
            AppDomain own = AppDomain.CreateDomain("a line asked about", null, AppDomain.CurrentDomain.SetupInformation);
            try
            {
                var bench = (MyFormationsUnit)own.CreateInstanceAndUnwrap(typeof(MyFormationsUnit).Assembly.FullName, typeof(MyFormationsUnit).FullName);
                foreach (string line in bench.RunAsked(Path.Combine(root, "line-asked"))) if (line[0] == '~') Console.WriteLine("  passed over: " + line.Substring(1)); else Check(line[0] == '+', line.Substring(1));
            }
            finally { AppDomain.Unload(own); }
        }

        // ---------------------------------------------------------------- the marks, without a game

        private sealed class LineAskedBench
        {
            /// <summary>A fault put on purpose between the marks and the checks; null: none.</summary>
            private string _fault;
            private readonly Dictionary<string, List<bool>> _found = new Dictionary<string, List<bool>>();
            private List<bool> _now;
            private void Check(bool ok, string what) { _now?.Add(ok); if (_fault == null) Program.Check(ok, what); }
            public void Group(Action part) { _found[part.Method.Name] = _now = new List<bool>(); try { part(); } finally { _now = null; } }

            /// <summary>The groups once more with a fault in their way: at least one check that passes without it has to fail.</summary>
            public void Noticed()
            {
                _now = null;
                foreach (var (fault, what, part) in new (string, string, Action)[]
                {
                    ("at one end", "the flags stand at the first 96 places", AsManyAsMayStand), ("at one end", "the flags stand at the first 96 places", ByChance), ("one more", "one flag more than may stand", AsManyAsMayStand), ("one more", "one flag more than may stand", TwoLines), ("bunched", "every second flag stands beside the one before", ByChance),
                    ("bunched", "every second flag stands beside the one before", TwoLines), ("spots alone", "a line gets no flags when spots are shown", WithSpots), ("shown at once", "a line is marked as soon as it was asked about", Named), ("other numbers", "the numbers beside it are one too large", Beside)
                })
                {
                    string threw = null;
                    List<bool> was = _found[part.Method.Name], now = _now = new List<bool>();
                    _fault = fault;
                    try { part(); } catch (Exception e) { threw = e.GetType().Name; } finally { _fault = null; _now = null; }
                    int noticed = now.Where((ok, i) => i < was.Count && was[i] && !ok).Count();
                    Program.Check(noticed > 0, "contract: these checks notice a fault: " + what + ": " + noticed + " of the " + was.Count + " checks in " + part.Method.Name + " fail that pass without it" + (threw == null ? "" : " (it threw " + threw + ")"));
                }
            }

            /// <summary>The small flags as the book has them, with the fault in them.</summary>
            private List<double[]> Flags(BattleMarkBook b)
            {
                List<double[]> f = b.Flags();
                if (f.Count == 0) return f;
                if (_fault == "at one end") return f.Select((p, i) => new[] { f[0][0] + i, p[1], p[2] }).ToList();
                if (_fault == "one more") return f.Concat(Enumerable.Repeat(f[0], 97 - f.Count > 0 ? 97 - f.Count : 1)).ToList();
                if (_fault == "bunched") return f.Select((p, i) => i % 2 == 1 ? new[] { f[i - 1][0] + 1, p[1], p[2] } : p).ToList();
                if (_fault == "spots alone") return f.Where(p => p[0] >= 5000).ToList();
                return f;
            }
            private void Asks(BattleMarkBook b, BattleOrder o, BattleLineTold t) { b.Lined(o, t); if (_fault == "shown at once" && t?.Name != null) b.Show(new[] { t.Name }); }
            private string Told(IEnumerable<string> lines)
            {
                string text = string.Join(" / ", lines);
                return _fault == "other numbers" ? Regex.Replace(text, @"\d+", m => (int.Parse(m.Value) + 1).ToString()) : text;
            }

            private static BattleOrder Order(string along = "left wall") => new BattleOrder { Formation = "archers 3", Do = "shape", Along = new List<BattleSpot> { new BattleSpot { Name = along } } };
            /// <summary>So many places in a row, one metre apart, the first at x: a flag's place says which one it is.</summary>
            private static BattleLineTold Line(int places, double x = 0, int men = 108) => new BattleLineTold
            {
                Formation = "archers 3", Men = men, Places = places, CanShoot = 64, Waiting = 21, WaitAt = "yard", NoRoom = 5, OtherFloors = 9, Length = 60, HeldBy = 12, LeftOut = 4, Thin = false, Arrows = 900,
                Stands = Enumerable.Range(0, places).Select(i => new[] { x + i, 50.0, 12 }).ToList(), At = new[] { x + places / 2.0, 50, 12 }, Face = new[] { 0.0, 1 }
            };
            private static string Shown(BattleMarkBook b) => string.Join(", ", b.Shown.Select(m => m.Name ?? "refused").DefaultIfEmpty("nothing"));
            private static bool Number(string text, int n) => Regex.IsMatch(text ?? "", @"(?<![\d.,])" + n + @"(?![\d]|[.,]\d)");

            public void Named()
            {
                var b = new BattleMarkBook();
                BattleLineTold one = Line(82), two = Line(40, 1000);
                Asks(b, Order(), one);
                Check(one.Name == "line 1" && b.Shown.Count == 0 && Flags(b).Count == 0, "battle-lieutenant.line-named: a line that was asked about gets a name, and as with spots nothing is marked before it is shown (" + one.Name + "; " + Shown(b) + ")");
                Asks(b, Order("gate"), two);
                Check(two.Name == "line 2", "battle-lieutenant.line-named: the next one another name (" + two.Name + ")");
                b.Show(new[] { "line 1" });
                MyMark m = b.Shown.SingleOrDefault();
                Check(m != null && m.Name == "line 1" && m.No == null && m.At != null && Math.Abs(m.At[0] - 41) < 0.01 && Math.Abs(m.At[1] - 50) < 0.01, "battle-lieutenant.line-named: it is marked by its name, at the middle of its front (" + Shown(b) + "; " + (m?.At == null ? "nowhere" : string.Join("/", m.At.Select(v => v.ToString(CultureInfo.InvariantCulture)))) + ")");
                b.Show(new[] { " Line 2 ", "line 9" });
                Check(Shown(b) == "line 2" && Flags(b).All(f => f[0] >= 1000), "battle-lieutenant.line-named: like a spot, whatever its capitals, and a line nobody asked about is passed over (" + Shown(b) + ")");
                Check(b.By("line 1") != null, "battle-lieutenant.line-named: line 1 is still known by its name (" + b.By("line 1")?.Name + ")");
                b.Show(new string[0]);
                Check(b.Shown.Count == 0 && Flags(b).Count == 0, "battle-lieutenant.marks-go: its mark and its flags go when I say so (" + Shown(b) + ", " + Flags(b).Count + " flags)");
                b.Show(new[] { "line 1" });
                b.Clear();
                Check(b.Shown.Count == 0 && Flags(b).Count == 0, "battle-lieutenant.marks-go: cleared, nothing of it is left on the field");
                int v = b.Version;
                b.Show(new[] { "line 1" });
                Check(b.Version != v, "contract, marks: Version tells that the marks have changed");
            }

            public void Beside()
            {
                var b = new BattleMarkBook();
                BattleLineTold t = Line(82);
                Asks(b, Order(), t);
                b.Show(new[] { "line 1" });
                string board = Told(b.Shown.Single().Lines);
                foreach (var (n, what) in new[] { (82, "how many have a place"), (108, "of how many"), (64, "how many can shoot"), (21, "how many wait"), (5, "for how many there is no ground at all"), (12, "how much the enemy holds") })
                    Check(Number(board, n), "battle-lieutenant.line-named: its numbers stand beside it: " + what + ", " + n + " (" + board + ")");
                Check(board.Contains("yard"), "battle-shaped.told-numbers: and where they wait (" + board + ")");
                // who has a place: neither those who wait nor those for whom there is no ground
                b = new BattleMarkBook();
                t = Line(100);
                t.Waiting = 10; t.NoRoom = 16;
                Asks(b, Order(), t);
                b.Show(new[] { "line 1" });
                board = Told(b.Shown.Single().Lines);
                Check(Number(board, 82) && Number(board, 10) && Number(board, 16) && !Number(board, 98), "contract, numbers: of 108 men 10 wait and 16 find no ground: 82 have a place, not 98 (" + board + ")");
                Check(board.Contains("10 wait at the yard, 16 find no ground there"), "contract, the words: those for whom there is no ground come right after those who wait (" + board + ")");
                b = new BattleMarkBook();
                t = Line(82);
                t.Waiting = 26; t.NoRoom = 0;
                Asks(b, Order(), t);
                b.Show(new[] { "line 1" });
                board = Told(b.Shown.Single().Lines);
                Check(Number(board, 26) && !board.Contains("ground"), "contract, the words: there is ground for everybody: nothing is said of it (" + board + ")");
                b = new BattleMarkBook();
                t = Line(82);
                t.HeldBy = null;
                Asks(b, Order(), t);
                b.Show(new[] { "line 1" });
                board = Told(b.Shown.Single().Lines) + " / " + b.Shown.Single().Short;
                Check(Number(board, 82) && !Regex.IsMatch(board, @"\benem", RegexOptions.IgnoreCase), "contract, numbers: while the men are still being placed what the enemy holds isn't known: nothing is said of him (" + board + ")");
                b = new BattleMarkBook();
                Asks(b, Order(), new BattleLineTold { Formation = "archers 3", Men = 108, Places = 82, Stands = Line(82).Stands });
                b.Show(new[] { "line 1" });
                board = Told(b.Shown.Single().Lines) + " / " + b.Shown.Single().Short;
                Check(Number(board, 82) && !board.Contains("-") && !Regex.IsMatch(board, @"\b(shoot|waits?|ground|enemy|holds?|null|NaN)\b"), "battle-shaped.told-numbers: only its men and its places are known: nothing is made up for the rest (" + board + ")");
            }

            /// <summary>What must hold for the small flags of one line: as many as may stand, each at one of the places, in their order, and evenly spread. Null when it does.</summary>
            private static string Wrong(List<double[]> flags, int places, double from, int most)
            {
                int want = Math.Min(places, most);
                if (flags.Count != want) return flags.Count + " flags instead of " + want;
                int[] at = flags.Select(f => (int)Math.Round(f[0] - from)).OrderBy(i => i).ToArray();
                if (flags.Any(f => Math.Abs(f[0] - from - Math.Round(f[0] - from)) > 0.001 || Math.Abs(f[1] - 50) > 0.001) || at.Any(i => i < 0 || i >= places)) return "a flag where no place is";
                if (at.Distinct().Count() != at.Length) return "two flags at one place";
                if (want < 2) return null;
                int[] steps = at.Zip(at.Skip(1), (a, c) => c - a).ToArray();
                int widest = steps.Max();
                if (widest - steps.Min() > 1) return "from flag to flag " + steps.Min() + " to " + widest + " places";
                if (at[0] > widest || places - 1 - at[at.Length - 1] > widest) return "no flag at one end: the first at place " + at[0] + ", the last at " + at[at.Length - 1] + " of " + places;
                return null;
            }

            public void AsManyAsMayStand()
            {
                foreach (int places in new[] { 1, 2, 50, 82, 95, 96, 97, 108, 191, 192, 193, 200, 500, 3000 })
                {
                    var b = new BattleMarkBook();
                    Asks(b, Order(), Line(places));
                    b.Show(new[] { "line 1" });
                    string wrong = Wrong(Flags(b), places, 0, BattleMarkBook.FlagsMost);
                    Check(wrong == null, "battle-lieutenant.flags-most: " + places + " places: " + Math.Min(places, 96) + " small flags, spread evenly over them (" + (wrong ?? "so it is") + ")");
                }
                Check(BattleMarkBook.FlagsMost == 96, "battle-lieutenant.flags-most: 96 at most, as set (" + BattleMarkBook.FlagsMost + ")");
            }

            private static SpotQuestion Ask(int spots) => SpotQuestion.Read(new JObject
            {
                ["id"] = "a1", ["what"] = "spots", ["for"] = "archers", ["men"] = 80, ["keep"] = true, ["see"] = new JArray(new JObject { ["name"] = "their infantry" }),
                ["try"] = new JArray(Enumerable.Range(0, spots).Select(i => new JObject { ["at"] = new JArray(5000 + 30 * i, 200, 5), ["face"] = new JArray(0, 1), ["width"] = 46, ["room"] = 80, ["stands"] = new JArray(Enumerable.Range(0, 6).Select(k => new JArray(5000 + 30 * i + k, 200, 5))) }))
            });

            public void WithSpots()
            {
                var b = new BattleMarkBook();
                b.Looked(Ask(7), Enumerable.Range(0, 7).Select(i => new SpotRow { Name = "spot " + (i + 1), At = new[] { 5000.0 + 30 * i, 200, 5 }, See = new List<SpotSeen> { new SpotSeen { Lines = 48, Free = 41, InRange = 37, Near = 72, Far = 118, Above = 4 } }, Hidden = new List<SpotSeen>(), Front = new List<double[]>() }).ToList());
                BattleLineTold t = Line(300);
                Asks(b, Order(), t);
                Check(t.Name == "line 1", "battle-lieutenant.line-named: a line's name has nothing to do with the spots' (" + t.Name + ")");
                b.Show(Enumerable.Range(1, 7).Select(i => "spot " + i).Concat(new[] { "line 1" }));
                List<double[]> f = Flags(b);
                int line = f.Count(p => p[0] < 1000);
                Check(b.Shown.Count == 8 && f.Count <= 96 && line > 0 && Enumerable.Range(0, 7).All(i => f.Any(p => p[0] >= 5000 + 30 * i && p[0] < 5006 + 30 * i)), "battle-lieutenant.flags-most: seven spots and a line of 300 places: 96 flags at most together, and each has some (" + Shown(b) + "; " + f.Count + ", " + line + " of them on the line)");
            }

            public void TwoLines()
            {
                var b = new BattleMarkBook();
                Asks(b, Order(), Line(200));
                Asks(b, Order("gate"), Line(150, 1000));
                b.Show(new[] { "line 1", "line 2" });
                List<double[]> f = Flags(b), one = f.Where(p => p[0] < 1000).ToList(), two = f.Where(p => p[0] >= 1000).ToList();
                string wrong = Wrong(one, 200, 0, one.Count) ?? Wrong(two, 150, 1000, two.Count);
                Check(f.Count <= 96 && one.Count > 0 && two.Count > 0 && wrong == null, "battle-lieutenant.flags-most: two lines at once: 96 at most together, on each evenly (" + one.Count + " and " + two.Count + "; " + (wrong ?? "evenly") + ")");
            }

            public void ByChance()
            {
                var r = new Random(7);
                var faults = new List<string>();
                for (int i = 0; i < 400; i++)
                {
                    int places = r.Next(1, r.Next(2) == 0 ? 130 : 1500);
                    var b = new BattleMarkBook();
                    Asks(b, Order(), Line(places));
                    b.Show(new[] { "line 1" });
                    string wrong = Wrong(Flags(b), places, 0, 96);
                    if (wrong != null) faults.Add(places + " places: " + wrong);
                }
                Check(faults.Count == 0, "battle-lieutenant.flags-most: four hundred lines made by chance: as many flags as places, 96 at most, always evenly spread (" + faults.Count + " wrong; " + (faults.FirstOrDefault() ?? "none") + ")");
            }

            public void Odd()
            {
                var b = new BattleMarkBook();
                var refused = new BattleLineTold { Why = "one point is no line" };
                Asks(b, Order(), refused);
                BattleLineTold good = Line(20);
                Asks(b, Order(), good);
                Check(refused.Name == null && good.Name == "line 1", "battle-lieutenant.line-named: a line that can't be told gets no name and uses none up, as with spots (" + (refused.Name ?? "none") + ", " + good.Name + ")");
                Asks(b, Order(), new BattleLineTold { Formation = "archers 3", Men = 10, Places = 0 });
                b.Show(new[] { "line 1", "line 2" });
                List<double[]> f = Flags(b);
                Check(f.Count == 20, "contract, marks: a line without a single place throws nothing and has no flags (" + f.Count + ", " + Shown(b) + ")");
                Asks(b, null, null);
                Asks(b, null, Line(5, 2000));
                Asks(b, Order(), null);
                Check(b.Shown != null && Flags(b) != null, "contract, marks: nor does no order or no answer at all");
            }
        }
    }

    internal sealed partial class MyFormationsUnit
    {
        public string[] RunAsked(string dir)
        {
            InstalledGame.Find();
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            GoAsked(dir);
            return _lines.ToArray();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void GoAsked(string dir)
        {
            try { var f = new Field(Check, dir); f.RunAsked(); _lines.AddRange(f.PassedOver); }
            catch (Exception e) { Check(false, "contract: a line could be asked about on the game's own types (" + (e.InnerException ?? e).ToString().Replace("\r\n", " | ") + ")"); }
        }

        private sealed partial class Field
        {
            private bool _askMine;                       // whose battle this is: my lieutenant's, or the enemy's agent's
            private int _askNo;
            private readonly List<string> _asks = new List<string>();   // what the stand-in for the reckoning was asked, one for each time

            private string AskFolder => _askMine ? _lieutenantFolder : _files;
            private string AskWhose => _askMine ? "my lieutenant" : "the enemy's agent";
            private T PartOf<T>() where T : class
            {
                object side = _askMine ? (object)_lieutenant : _agent;
                return (T)side.GetType().GetFields(All).FirstOrDefault(f => f.FieldType == typeof(T))?.GetValue(side);
            }

            public void RunAsked()
            {
                Set(typeof(Mission), "_current", Bare<Mission>());
                Engine();
                NoScripts();
                var h = new Harmony("smoketest.line-asked");   // no campaign around this battle, and what is said on the screen is kept
                h.Patch(AccessTools.Method(typeof(BattleAgent).Assembly.GetType("BannerlordAgents.Ui"), "Say"), prefix: new HarmonyMethod(typeof(Field).GetMethod("Shown", All)));
                foreach (MethodBase none in new MethodBase[] { AccessTools.PropertyGetter(typeof(TaleWorlds.CampaignSystem.MapEvents.MapEvent), "PlayerMapEvent"), AccessTools.PropertyGetter(typeof(TaleWorlds.CampaignSystem.Party.MobileParty), "MainParty") }) h.Patch(none, prefix: new HarmonyMethod(typeof(Field).GetMethod("Nothing", All)));
                foreach (string s in new[] { "Now", "ToHours" }) h.Patch(AccessTools.PropertyGetter(typeof(TaleWorlds.CampaignSystem.CampaignTime), s), prefix: new HarmonyMethod(typeof(Field).GetMethod("Skip", All)));
                foreach (MethodInfo when in typeof(BattleAgent).Assembly.GetType("BannerlordAgents.Text").GetMethods(All).Where(m => m.Name == "When" && m.ReturnType == typeof(string))) h.Patch(when, prefix: new HarmonyMethod(typeof(Field).GetMethod("SomeDay", All)));
                ISee(true);
                foreach (bool mine in new[] { true, false })
                {
                    if (!GroupPieces.Has(mine ? "through my lieutenant" : "through the enemy's agent", "through my lieutenant", "through the enemy's agent")) continue;
                    _askMine = mine;
                    foreach (Action part in new Action[] { FieldByField, NotKnown, WhyNot, EachFrame, SixSeconds, TwoAtOnce, CantBeRead, CantBeGiven, AtACastle, ItsNames, ShownByName, NobodyIsOrdered, BeforeTheFightAsked, Reckons, ReckonsBefore, ReckonsAtACastle })
                    {
                        _askWas[AskWhose + part.Method.Name] = _askNow = new List<bool>();
                        try { part(); }
                        catch (Exception e) { _check(false, "contract: " + part.Method.Name + " ran to its end without an exception, " + AskWhose + " (" + (e.InnerException ?? e).ToString().Replace("\r\n", " | ") + ")"); }
                        finally { _askNow = null; }
                    }
                    AskNoticed();
                }
                if (GroupPieces.Has("a line taken", "through my lieutenant", "through the enemy's agent")) try { TakenLine(h); }
                catch (Exception e) { _check(false, "contract: TakenLine ran to its end without an exception, " + AskWhose + " (" + (e.InnerException ?? e).ToString().Replace("\r\n", " | ") + ")"); }
                NoLines();
                _roomThere = false;
            }

            // ---------- that these checks notice a fault ----------

            private string _askFault;                    // put on purpose between the game's part and the checks; null: none
            private readonly Dictionary<string, List<bool>> _askWas = new Dictionary<string, List<bool>>();   // what each check of a part found, in their order
            private List<bool> _askNow;
            private void AskCheck(bool ok, string what) { _askNow?.Add(ok); if (_askFault == null) _check(ok, what); }

            /// <summary>Each part once more with a fault in its way: at least one check that passes without it has to fail. Both sides go through the same checks, so the enemy's shows only what is different there.</summary>
            private void AskNoticed()
            {
                var all = new List<(string fault, string what, Action part)> { ("another copy", "every number one too large, the places written, the name on the wrong side", FieldByField), ("another copy", "every number one too large, the places written, the name on the wrong side", ItsNames) };
                if (_askMine) all.AddRange(new (string, string, Action)[]
                {
                    ("zeros", "0 stands for what isn't known", NotKnown), ("no reason", "why is left out", WhyNot), ("no reason", "why is left out", CantBeRead), ("no reason", "why is left out", CantBeGiven), ("no reason", "why is left out", ReckonsBefore), ("zeros", "0 stands for what isn't known", ReckonsBefore), ("twice", "it is asked twice in a frame", EachFrame), ("goes on", "it is still asked after seven seconds", SixSeconds),
                    ("another id", "the answer has another question's id", TwoAtOnce), ("another copy", "every number one too large", AtACastle), ("marked", "a line is marked as soon as it was asked about", ShownByName), ("ordered", "a formation is ordered while its line is reckoned", NobodyIsOrdered),
                    ("moved", "one man takes a step while its line is reckoned", NobodyIsOrdered), ("ordered", "a formation is ordered before the fight", BeforeTheFightAsked), ("another copy", "every number one too large", Reckons), ("another copy", "every number one too large", ReckonsAtACastle)
                });
                foreach (var (fault, what, part) in all)
                {
                    string threw = null;
                    List<bool> was = _askWas[AskWhose + part.Method.Name], now = _askNow = new List<bool>();
                    _askFault = fault;
                    try { part(); } catch (Exception e) { threw = (e.InnerException ?? e).GetType().Name; } finally { _askFault = null; _askNow = null; }
                    int noticed = now.Where((ok, i) => i < was.Count && was[i] && !ok).Count();
                    _check(noticed > 0, "contract: these checks notice a fault, " + AskWhose + ": " + what + ": " + noticed + " of the " + was.Count + " checks in " + part.Method.Name + " fail that pass without it" + (threw == null ? "" : " (it threw " + threw + ")"));
                }
            }

            /// <summary>An answer as the file has it, with the fault in it.</summary>
            private JObject AskTwisted(JObject a)
            {
                if (a == null || _askFault == null) return a;
                if (_askFault == "no reason") a.Remove("why");
                if (_askFault == "another id") a["id"] = "a1";
                if (_askFault == "zeros") foreach (string f in Reckoned) if (Empty(a[f])) a[f] = 0;
                if (_askFault == "marked" && _askMine && !Empty(a["name"])) _lieutenant.Mark(new List<string> { (string)a["name"] });
                if (_askFault != "another copy") return a;
                foreach (JProperty p in a.Properties().ToList()) if (p.Value.Type == JTokenType.Integer || p.Value.Type == JTokenType.Float) p.Value = (double)p.Value + 1;
                a["stands"] = new JArray();
                if (_askMine) a.Remove("name"); else a["name"] = "line 1";
                return a;
            }

            /// <summary>A battle in the open, both armies on the field, the fight begun or not yet.</summary>
            private void AskField(bool fight = true)
            {
                _asks.Clear(); NoLines();
                if (_askMine) { _roomThere = true; Army(fight); }
                else
                {
                    if (!fight) _least = 0;
                    try { Theirs(); } finally { _least = null; }
                    if (fight) Begins("{'wake': 1, 'orders': []}");
                }
                if (!fight) AskPlacing();
                Calls.Clear(); _touched.Clear();
            }

            /// <summary>The game's own sign that men are still being placed: its part for that is in the battle, and it isn't finished. Only then does the game hide the defenders from me, the attacker.</summary>
            private void AskPlacing()
            {
                var placing = Bare<BattleDeploymentMissionController>();
                Set(placing, "Mission", _m);
                foreach (string list in new[] { "MissionBehaviors", "MissionLogics" }) ((System.Collections.IList)Of(typeof(Mission), list).GetValue(_m)).Add(placing);
                for (int i = 0; i < 5; i++) AskFrame();
            }

            /// <summary>In the place of the reckoning: what it answers, and what it was asked.</summary>
            private void Instead(Func<BattleOrder, BattleLineTold> line) => PartOf<BattleAsker>().Line = o => { _asks.Add(o == null ? "nothing" : o.Formation + "|" + o.Do + "|" + o.Shape + "|" + string.Join("+", (o.Along ?? new List<BattleSpot>()).Select(s => s.Name ?? string.Join("/", (s.Point ?? new double[0]).Select(v => v.ToString(CultureInfo.InvariantCulture)))))); if (_askFault == "ordered") AskMen.SetMovementOrder(MovementOrder.MovementOrderRetreat); if (_askFault == "moved") { Agent a = MenOf(AskMen).First(); Quietly(() => PutAt(a, a.Position.x + 1, a.Position.y)); } return line(o); };

            private void AskFrame() { Alive(); int n = _askFault == "twice" ? 2 : 1; if (_askMine) Frames(n); else Beats(n); _askLines?.OnMissionTick(0.1f); }
            private MissionLogic _askLines;              // the game's part that lays the shaped formation, where a check wants its reckoning
            private string AskPut(string order, string rest = "")
            {
                string id = "a" + (100 + ++_askNo), to = Path.Combine(AskFolder, "look-" + id + ".json");
                File.WriteAllText(to + ".tmp", ("{'id': '" + id + "', 'what': 'line'" + (order == null ? "" : ", 'order': " + order) + rest + "}").Replace('\'', '"'));
                File.Move(to + ".tmp", to);
                return id;
            }
            private string AskFile(string id) => Path.Combine(AskFolder, "look-" + id + ".out.json");
            private JObject AskOut(string id, int ms = 4000)
            {
                var since = Stopwatch.StartNew();
                while (!File.Exists(AskFile(id)) && since.ElapsedMilliseconds < ms) { AskFrame(); System.Threading.Thread.Sleep(4); }
                return File.Exists(AskFile(id)) ? AskTwisted(JObject.Parse(Whole(AskFile(id)))) : null;
            }
            private JObject Asked(string order, int ms = 4000) => AskOut(AskPut(order), ms);
            /// <summary>Two lines of thirty metres in the open, twenty and forty metres ahead: this side of a castle no place has a name.</summary>
            private const string Near = "{'formation': 'archers', 'do': 'shape', 'along': [[20, -15], [20, 15]], 'shape': 'line'}", Farther = "{'formation': 'archers', 'do': 'shape', 'along': [[40, -15], [40, 15]], 'shape': 'line'}";
            private static bool IsFar(BattleOrder o) => o.Along[0].Point[0] > 30;

            /// <summary>The contract's own example, with places, middle and direction beside it, which stay in the game.</summary>
            private static BattleLineTold Example(int places = 82) => new BattleLineTold
            {
                Formation = "archers", Men = 108, Places = places, CanShoot = 64, Waiting = 21, WaitAt = "yard", NoRoom = 5, OtherFloors = 9, Length = 60, HeldBy = 0, LeftOut = 4, Thin = false, Arrows = 900,
                Stands = Enumerable.Range(0, places).Select(i => new[] { 777.25 + i, 666.5, 12 }).ToList(), At = new[] { 555.25, 666.5, 12 }, Face = new[] { 0.6, 0.8 }
            };
            /// <summary>A line with room for so many of its men; the others wait.</summary>
            private static BattleLineTold Full(int places, int waiting) { BattleLineTold t = Example(places); t.Men = places + waiting; t.Waiting = waiting; t.NoRoom = 0; return t; }
            private static bool Empty(JToken t) => t == null || t.Type == JTokenType.Null;
            private static string One(JToken t) => t == null ? "nothing" : t.ToString(Newtonsoft.Json.Formatting.None);
            private static readonly string[] Reckoned = { "men", "places", "can_shoot", "waiting", "wait_at", "no_room", "other_floors", "length", "held_by", "left_out", "thin" };

            // ---------- what stands in the file ----------

            private void FieldByField()
            {
                AskField();
                Instead(o => Example());
                string id = AskPut(Near);
                JObject a = AskOut(id);
                AskCheck(a != null && (string)a["id"] == id, "contract, the question: " + AskWhose + ": it is answered in look-" + id + ".out.json, with its id (" + One(a) + ")");
                if (a == null) return;
                AskCheck(_asks.Count == 1 && _asks[0] == "archers|shape|line|20/-15+20/15", "contract, the question: " + AskWhose + ": asked was the order as it stands in the file (" + string.Join("; ", _asks) + ")");
                foreach (var want in JObject.Parse("{'why': null, 'formation': 'archers', 'men': 108, 'places': 82, 'can_shoot': 64, 'waiting': 21, 'wait_at': 'yard', 'no_room': 5, 'other_floors': 9, 'length': 60, 'held_by': 0, 'left_out': 4, 'thin': false}".Replace('\'', '"')).Properties())
                {
                    JToken got = a[want.Name];
                    bool same = Empty(want.Value) ? Empty(got) : !Empty(got) && (want.Value.Type == JTokenType.Integer ? (got.Type == JTokenType.Integer || got.Type == JTokenType.Float) && Math.Abs((double)got - (double)want.Value) < 0.001 : JToken.DeepEquals(got, want.Value));
                    AskCheck(same, "contract, the question: " + AskWhose + ": " + want.Name + " " + One(want.Value) + " (" + One(got) + ")");
                }
                string text = Whole(AskFile(id));
                AskCheck(a["stands"] == null && a["at"] == null && a["face"] == null && !Regex.IsMatch(text, "stands|\"at\"|\"face\"", RegexOptions.IgnoreCase) && !text.Contains("777.25") && !text.Contains("555.25") && !text.Contains("666.5"), "contract, the question: " + AskWhose + ": the places, the middle and the direction aren't written (" + text + ")");
                string[] more = a.Properties().Select(p => p.Name).Except(new[] { "id", "why", "name", "formation" }.Concat(Reckoned)).ToArray();
                AskCheck(more.Except(new[] { "arrows" }).Count() == 0, "contract, the question: " + AskWhose + ": and nothing the contract doesn't name (more: " + (more.Length == 0 ? "none" : string.Join(", ", more)) + ")");
                // numbers with a fraction, on a computer that writes them with a comma
                Instead(o => { BattleLineTold t = Example(); t.Length = 60.5; t.HeldBy = 12.25; t.Thin = true; t.WaitAt = "behind"; return t; });
                a = Asked(Near);
                AskCheck(a != null && !Empty(a["length"]) && Math.Abs((double)a["length"] - 60.5) < 0.06 && Math.Abs((double)a["held_by"] - 12.25) < 0.3 && (bool)a["thin"] && (string)a["wait_at"] == "behind", "contract, the question: " + AskWhose + ": 60.5 m of which the enemy holds 12.25, far apart, waiting behind it (" + One(a) + ")");
            }

            private void NotKnown()
            {
                AskField();
                Instead(o => new BattleLineTold { Formation = "archers", Men = 108, Places = 82 });
                JObject a = Asked(Near);
                AskCheck(a != null && (int?)a["men"] == 108 && (int?)a["places"] == 82 && Reckoned.Skip(2).All(f => Empty(a[f])) && Empty(a["why"]), "contract, the question: " + AskWhose + ": what isn't known isn't made up: no 0 and no -1 stands for it (" + One(a) + ")");
            }

            private void WhyNot()
            {
                AskField();
                Instead(o => new BattleLineTold { Why = "the left wall has fallen" });
                JObject a = Asked(Near);
                AskCheck(a != null && (string)a["why"] == "the left wall has fallen" && Reckoned.All(f => Empty(a[f])) && Empty(a["name"]), "contract, the question: " + AskWhose + ": why it can't be told, and no numbers and no name with it (" + One(a) + ")");
            }

            // ---------- when it is asked and when it is answered ----------

            private void EachFrame()
            {
                AskField();
                bool ready = false;
                Instead(o => ready ? Example() : null);
                string id = AskPut(Near);
                for (int i = 0; i < 500 && _asks.Count == 0; i++) { AskFrame(); System.Threading.Thread.Sleep(4); }
                int first = _asks.Count;
                var each = new List<int>();
                for (int i = 0; i < 30; i++) { int had = _asks.Count; AskFrame(); each.Add(_asks.Count - had); }
                bool early = File.Exists(AskFile(id));
                AskCheck(first > 0 && each.All(n => n == 1), "contract, the question: " + AskWhose + ": it isn't ready yet: it is asked again in each frame, once (" + first + " at first; then in thirty frames " + string.Join(" ", each) + ")");
                AskCheck(!early && _asks.Distinct().Count() == 1, "contract, the question: " + AskWhose + ": nothing is written meanwhile, and it stays the same question (" + (early ? Whole(AskFile(id)) : "no file") + "; " + string.Join("; ", _asks.Distinct()) + ")");
                ready = true;
                AskFrame();
                int then = _asks.Count;
                JObject a = AskOut(id);
                AskCheck(a != null && (int?)a["places"] == 82, "contract, the question: " + AskWhose + ": as soon as it is ready it is answered (" + One(a) + ")");
                for (int i = 0; i < 20; i++) AskFrame();
                AskCheck(_asks.Count == then, "contract, the question: " + AskWhose + ": and not asked again after that (" + (_asks.Count - then) + " times more)");
            }

            /// <summary>The battle's clock and the one on the wall go alike here, so it doesn't matter by which of them the six seconds are counted.</summary>
            private void SixSeconds()
            {
                AskField();
                Instead(o => null);
                string id = AskPut(Near);
                for (int i = 0; i < 500 && _asks.Count == 0; i++) { AskFrame(); System.Threading.Thread.Sleep(4); }
                var since = Stopwatch.StartNew();
                int frames = 0;
                double last = 0;
                while (since.Elapsed.TotalSeconds < 8.5)
                {
                    int had = _asks.Count;
                    AskFrame();
                    frames++;
                    if (frames == 70 && _askFault == "goes on") AskPut(Near);
                    if (_asks.Count > had) last = since.Elapsed.TotalSeconds;
                    double ahead = frames * 0.1 - since.Elapsed.TotalSeconds;
                    if (ahead > 0) System.Threading.Thread.Sleep((int)(ahead * 1000));
                }
                AskCheck(last > 5 && last < 7, "contract, the question: " + AskWhose + ": never ready: after six seconds nobody waits for it any more and it isn't asked again (last asked after " + last.ToString("0.0", CultureInfo.InvariantCulture) + " s of 8.5; " + (File.Exists(AskFile(id)) ? Whole(AskFile(id)) : "no answer written") + ")");
                Instead(o => Example());
                JObject a = Asked(Near);
                AskCheck(a != null && (int?)a["places"] == 82, "battle-spots.own-trouble: " + AskWhose + ": the next question is answered as ever (" + One(a) + ")");
            }

            private void TwoAtOnce()
            {
                AskField();
                bool ready = false;
                Instead(o => IsFar(o) ? Example(11) : ready ? Example() : null);
                string one = AskPut(Near), two = AskPut(Farther);
                for (int i = 0; i < 40; i++) { AskFrame(); System.Threading.Thread.Sleep(4); }
                ready = true;
                JObject a = AskOut(one), b = AskOut(two);
                AskCheck((int?)a?["places"] == 82 && (string)a["id"] == one && (int?)b?["places"] == 11 && (string)b["id"] == two, "contract, the question: " + AskWhose + ": two at once, the first of them not ready yet: each gets its own answer (" + One(a) + " / " + One(b) + ")");
                // another kind of question while a line isn't ready: whether it has to wait for the line stands nowhere, but none is forgotten
                ready = false;
                one = AskPut(Near);
                for (int i = 0; i < 10; i++) { AskFrame(); System.Threading.Thread.Sleep(4); }
                string look = "a" + (100 + ++_askNo);
                File.WriteAllText(Path.Combine(AskFolder, "look-" + look + ".json"), "{\"id\": \"" + look + "\", \"what\": \"field\"}");
                AskOut(look, 300);
                ready = true;
                a = AskOut(one);
                JObject c = AskOut(look);
                AskCheck(c?["moment"] is JObject && (int?)a?["places"] == 82, "contract, the question: " + AskWhose + ": a look at the field while a line isn't ready yet: once it is, both are answered (" + (c == null ? "no look" : "the look") + ", " + (a == null ? "no line" : "the line") + ")");
            }

            private void CantBeRead()
            {
                AskField();
                Instead(o => Example());
                foreach (var (what, order) in new[] { ("no order at all", null), ("nothing in it", "{}"), ("an order that is a word", "'left wall'"), ("no line", "{'formation': 'archers', 'do': 'shape'}"), ("no formation", "{'do': 'shape', 'along': ['left wall']}"), ("one point", "{'formation': 'archers', 'do': 'shape', 'along': [[10, 0]]}"),
                    ("a line without places", "{'formation': 'archers', 'do': 'shape', 'along': []}"), ("thirteen places", "{'formation': 'archers', 'do': 'shape', 'along': [" + string.Join(", ", Enumerable.Range(0, 13).Select(i => "[" + i * 5 + ", 0]")) + "]}") })
                {
                    _asks.Clear();
                    JObject a = Asked(order, 2500);
                    AskCheck(a != null && !string.IsNullOrWhiteSpace((string)a["why"]) && Reckoned.All(f => Empty(a[f])) && _asks.Count == 0, "contract, the question: " + AskWhose + ": one that can't be read (" + what + ") is answered with why, and nothing is reckoned (" + One(a) + "; asked " + _asks.Count + " times)");
                }
            }

            private void AskCastle()
            {
                _asks.Clear(); NoLines();
                if (_askMine) { _roomThere = true; Siege(true); } else { Theirs(() => Castle(true)); Begins("{'wake': 1, 'orders': []}"); }
                Calls.Clear(); _touched.Clear();
            }

            /// <summary>At a castle a place has a name, and a wall alone is a line.</summary>
            private void AtACastle()
            {
                AskCastle();
                Instead(o => Example());
                foreach (var (what, along) in new[] { ("a wall by its name", "['left wall']"), ("one place alone without a list", "'left wall'"), ("from a wall to a gate", "['left wall', 'outer gate']") })
                {
                    _asks.Clear();
                    JObject a = Asked("{'formation': 'archers', 'do': 'shape', 'along': " + along + ", 'edge': 'inner'}");
                    AskCheck((int?)a?["places"] == 82 && _asks.LastOrDefault()?.StartsWith("archers|shape||left wall") == true && _asks.Last().EndsWith("outer gate") == along.Contains("gate"), "battle-shaped.one-name: " + AskWhose + ": at a castle: " + what + " (" + One(a) + "; " + _asks.LastOrDefault() + ")");
                }
                _asks.Clear();
                JObject moon = Asked("{'formation': 'archers', 'do': 'shape', 'along': ['left wall', 'the moon']}");
                AskCheck(((string)moon?["why"] ?? "").Contains("moon") && Reckoned.All(f => Empty(moon[f])) && _asks.Count == 0, "contract, the question: " + AskWhose + ": at a castle: a place nobody knows is named in why (" + One(moon) + ")");
            }

            // ---------- its name and its mark ----------

            private void ItsNames()
            {
                AskField();
                bool well = true;
                Instead(o => well ? Example() : new BattleLineTold { Why = "no way there" });
                JObject a = Asked(Near);
                well = false;
                JObject no = Asked(Near);
                well = true;
                JObject b = Asked(Farther);
                if (_askMine) AskCheck((string)a?["name"] == "line 1" && Empty(no?["name"]) && (string)b?["name"] == "line 2", "battle-lieutenant.line-named: on my side each line that was asked about gets a name, and one that can't be told uses up none (" + One(a?["name"]) + ", " + One(no?["name"]) + ", " + One(b?["name"]) + ")");
                else AskCheck(a != null && b != null && Empty(a["name"]) && Empty(b["name"]), "contract, the question: on the enemy's side no line has a name (" + One(a) + ")");
            }

            private void ShownByName()
            {
                if (!_askMine)
                {
                    AskCheck(PartOf<BattleMarkBook>() == null, "contract, the question: and nothing of the enemy's is kept to be marked");
                    return;
                }
                AskField();
                Instead(o => IsFar(o) ? Full(200, 100) : Example());
                Asked(Near);
                Asked(Farther);
                List<string> marks = _lieutenant.Marks ?? new List<string>();
                AskCheck(marks.Count == 0, "battle-lieutenant.marks: asked about and not shown: nothing is marked yet (" + string.Join(" / ", marks) + ")");
                _lieutenant.Mark(new List<string> { "line 2" });
                AskFrame();
                marks = _lieutenant.Marks ?? new List<string>();
                AskCheck(marks.Count == 1 && marks[0].Contains("line 2") && marks[0].Contains("200") && marks[0].Contains("300"), "battle-lieutenant.line-named: \"mark\" shows it on the field by its name, with its numbers (" + string.Join(" / ", marks) + ")");
                var book = PartOf<BattleMarkBook>();
                List<double[]> flags = book?.Flags();
                int[] at = (flags ?? new List<double[]>()).Select(f => (int)Math.Round(f[0] - 777.25)).OrderBy(i => i).ToArray(), steps = at.Zip(at.Skip(1), (x, y) => y - x).ToArray();
                AskCheck(at.Length == 96 && steps.Max() - steps.Min() <= 1 && at[0] <= 3 && at[95] >= 196, "battle-lieutenant.flags-most: with 96 small flags spread evenly over its 200 places (" + at.Length + ", from " + at.FirstOrDefault() + " to " + at.LastOrDefault() + ", steps " + (steps.Length == 0 ? "none" : steps.Min() + " to " + steps.Max()) + ")");
                _lieutenant.Mark(new List<string> { "line 1", "line 2" });
                AskFrame();
                AskCheck((_lieutenant.Marks ?? new List<string>()).Count == 2 && book.Flags().Count <= 96, "battle-lieutenant.line-named: both at once, with no more flags than may stand (" + string.Join(" / ", _lieutenant.Marks) + "; " + book.Flags().Count + ")");
                _lieutenant.Mark(new List<string>());
                AskFrame();
                AskCheck((_lieutenant.Marks ?? new List<string>()).Count == 0 && book.Flags().Count == 0, "battle-lieutenant.marks-go: and an empty \"mark\" takes them away (" + string.Join(" / ", _lieutenant.Marks) + ")");
            }

            // ---------- nobody moves ----------

            private Formation AskMen => (_askMine ? _mine : _theirs).GetFormation(R);
            /// <summary>All a formation was told last, and where its men stand.</summary>
            private string AskState() => string.Join("; ", new[] { _mine, _theirs }.SelectMany(t => t.FormationsIncludingEmpty).Where(f => f.CountOfUnits > 0).Select(f => NameOf(f) + " " + Does(f) + " " + f.ArrangementOrder.OrderEnum + " " + f.FacingOrder.OrderEnum + " " + f.FiringOrder.OrderEnum + " " + f.Width.ToString("0.0", CultureInfo.InvariantCulture) + " " + f.IsAIControlled
                + " " + string.Join(",", MenOf(f).Select(a => a.Position.x.ToString("0.0", CultureInfo.InvariantCulture) + "/" + a.Position.y.ToString("0.0", CultureInfo.InvariantCulture)))));

            /// <summary>A question asked and answered, and what became of the formations meanwhile.</summary>
            private JObject WhileNobodyMoves(string order, string what)
            {
                for (int i = 0; i < 20; i++) AskFrame();
                Calls.Clear(); _touched.Clear();
                List<string> given = _askMine ? _lieutenant.Given.ToList() : null;
                if (_askMine) _lieutenant.Since();
                string before = AskState();
                JObject a = Asked(order, 7000);
                for (int i = 0; i < 30; i++) AskFrame();
                AskCheck(a != null && Calls.Count == 0, "battle-lieutenant.line-asked: " + AskWhose + ", " + what + ": nobody is ordered anywhere: not one order, shape, width or facing was set for any formation (" + All0(Calls) + "; " + One(a) + ")");
                AskCheck(AskState() == before, "battle-lieutenant.where-shows: " + AskWhose + ", " + what + ": every man stands where he stood, under the order he had");
                if (!_askMine) return a;
                List<string> since = _lieutenant.Since() ?? new List<string>();
                AskCheck(_lieutenant.Given.SequenceEqual(given) && since.Count == 0 && _touched.Count == 0 && _out == null, "battle-lieutenant.whose-men: " + what + ": a formation that was only asked about isn't given to it (" + Has() + "; since " + All0(since) + ")");
                _lieutenant.Mark(new List<string> { (string)a?["name"] ?? "line 1" });
                for (int i = 0; i < 10; i++) AskFrame();
                int flags = PartOf<BattleMarkBook>().Flags().Count;
                AskCheck((string)a?["name"] == "line 1" && flags > 0 && flags <= 96 && Calls.Count == 0 && AskState() == before, "battle-lieutenant.line-asked: " + what + ": it can show me the places on the field, and nobody moves for that either (" + One(a?["name"]) + ", " + flags + " flags; " + All0(Calls) + ")");
                return a;
            }

            private void NobodyIsOrdered()
            {
                AskField();
                Instead(o => Example());
                WhileNobodyMoves(Near, "with made-up numbers");
            }

            private void CantBeGiven()
            {
                AskField();
                Instead(o => Example());
                foreach (var (what, order, word) in new[]
                {
                    ("a formation nobody has", Near.Replace("archers", "archers 9"), "archers 9"), ("a formation of the other army", Near.Replace("archers", "their infantry"), "their infantry"), ("a place nobody knows", "{'formation': 'archers', 'do': 'shape', 'along': ['the moon']}", "moon"),
                    ("a width under one metre", Near.Replace("'shape': 'line'", "'width': 0.2"), "wid|0.2")
                })
                {
                    _asks.Clear();
                    JObject a = Asked(order);
                    AskCheck(Regex.IsMatch((string)a?["why"] ?? "", word, RegexOptions.IgnoreCase) && Reckoned.All(f => Empty(a[f])) && _asks.Count == 0, "contract, the question: " + AskWhose + ": " + what + ": why it can't be told names it, and nothing is reckoned (" + One(a) + ")");
                }
            }

            private void BeforeTheFightAsked()
            {
                AskField(false);
                Instead(o => Example());
                JObject a = WhileNobodyMoves(Near, "before the fight");
                AskCheck((int?)a?["places"] == 82, "contract, the question: " + AskWhose + " can ask before the fight, too (" + One(a) + ")");
            }

            // ---------- with the reckoning of the places itself, where it is there (contract battle-shaped, section 7) ----------

            /// <summary>The part that lays the shaped formation joins this battle, as it does in the game. How it does stands in no contract: it is looked for by its name.</summary>
            private bool CanReckon(string what)
            {
                Type part = typeof(BattleHands).Assembly.GetType("BannerlordAgents.Battle.BattleShaped");
                ConstructorInfo make = part?.GetConstructors(All).FirstOrDefault(c => !c.IsStatic && c.GetParameters().Length == 1 && c.GetParameters()[0].ParameterType == typeof(BattleOptions));
                if (make == null || !typeof(MissionLogic).IsAssignableFrom(part) || typeof(BattleHands).GetMethod("AskLine", All) == null)
                {
                    _askOver.Add("~" + AskWhose + ", " + what + ": nothing in this version reckons a line's places, or it joins a battle in another way");
                    return false;
                }
                _askLines = (MissionLogic)make.Invoke(new object[] { BattleOptions.Read(new[] { "battle_shaped = on" }) });
                Set(_askLines, "Mission", _m);
                foreach (string list in new[] { "MissionBehaviors", "MissionLogics" }) ((System.Collections.IList)Of(typeof(Mission), list).GetValue(_m)).Add(_askLines);
                foreach (FieldInfo f in part.GetFields(All)) if (f.IsStatic && f.FieldType == part) f.SetValue(null, _askLines);   // the one of this battle
                AskFrame();
                return true;
            }
            private void NoLines()
            {
                if (_askLines == null) return;
                System.Reflection.MethodInfo end = _askLines.GetType().GetMethod("OnEndMission", All);   // the battle is over: it lets go of all lines
                try { end?.Invoke(_askLines, null); } catch (TargetInvocationException) { }
                foreach (FieldInfo f in _askLines.GetType().GetFields(All)) if (f.IsStatic && f.FieldType == _askLines.GetType()) f.SetValue(null, null);
                _askLines = null;
            }
            private readonly List<string> _askOver = new List<string>();
            public IEnumerable<string> PassedOver => _askOver;

            private void Reckons()
            {
                AskField();
                if (!CanReckon("in the fight")) return;
                int men = AskMen.CountOfUnits;
                JObject a = WhileNobodyMoves(Near, "reckoned by the game's side");
                AskCheck(a != null && Empty(a["why"]) && (int?)a["men"] == men && !Empty(a["places"]) && (int)a["places"] >= men, "battle-lieutenant.line-asked: " + AskWhose + ": thirty metres of open field have room for its " + men + " archers (" + One(a) + ")");
                AskCheck(a != null && !Empty(a["length"]) && Math.Abs((double)a["length"] - 30) < 2, "battle-shaped.told-numbers: " + AskWhose + ": and are thirty metres long (" + One(a?["length"]) + ")");
                AskCheck(a != null && !Empty(a["held_by"]) && !Empty(a["no_room"]) && (int)a["no_room"] == 0, "contract, numbers: " + AskWhose + ": in the fight what the enemy holds of it is told, and that there is ground for everybody (held " + One(a?["held_by"]) + ", no ground " + One(a?["no_room"]) + ")");
                JObject again = Asked(Near, 7000);
                AskCheck(again != null && Reckoned.All(f => One(again[f]) == One(a?[f])), "battle-lieutenant.line-asked: " + AskWhose + ": asked twice, nobody having moved, it has the same numbers (" + One(again) + ")");
                JObject moon = Asked(Near.Replace("'shape': 'line'", "'face': 'the moon'"), 7000);
                AskCheck(Regex.IsMatch((string)moon?["why"] ?? "", "moon"), "contract, checks of an order: " + AskWhose + ": they shall look at a place nobody knows: why names it, and no line is made up that looks somewhere else (" + One(moon) + ")");
                JObject seen = Asked(Near.Replace("'shape': 'line'", "'face': 'their infantry'"), 7000);
                AskCheck(seen != null && Empty(seen["why"]) && !Empty(seen["places"]), "battle-spots.may-know: " + AskWhose + ": once the fight has begun they may look at one of their formations (" + One(seen) + ")");
                if (!_askMine) return;
                // the same line given: what its row says then is what the question said. Who waits isn't compared: nobody walks to his place on this field
                MySideTaken t = Give(Orders("{'formation': 'archers', 'do': 'shape', 'along': [[20, -15], [20, 15]], 'shape': 'line'}"));
                BattleFormation row = null;
                var since = Stopwatch.StartNew();
                while (since.ElapsedMilliseconds < 5000 && (row = Own(R))?.Places == null) { AskFrame(); System.Threading.Thread.Sleep(4); }
                AskCheck(t.Any && row?.Places != null && a != null && row.Men == (int?)a["men"] && row.Places == (int?)a["places"] && row.CanShoot == (int?)a["can_shoot"] && row.OtherFloors == (int?)a["other_floors"] && row.Thin == (bool?)a["thin"] && Math.Abs((row.Length ?? -1) - (double)a["length"]) < 0.6,
                    "battle-lieutenant.line-asked: the same numbers: the line is given now, and its row says what the question said (" + (row == null ? "no row" : row.Men + " men, " + row.Places + " places, " + row.CanShoot + " can shoot, " + row.Waiting + " wait, for " + row.NoRoom + " no ground, " + row.OtherFloors + " on other floors, " + row.Length + " m, thin " + row.Thin) + "; refused " + All0(t.Refused) + "; asked " + One(a) + ")");
            }

            /// <summary>My army storms a made-up castle whose left wall is twelve metres long.</summary>
            private void ReckonsAtACastle()
            {
                AskCastle();
                if (!CanReckon("at a castle")) return;
                JObject a = WhileNobodyMoves("{'formation': 'archers', 'do': 'shape', 'along': 'left wall'}", "along a wall");
                AskCheck(a != null && Empty(a["why"]) && !Empty(a["length"]) && Math.Abs((double)a["length"] - 12) < 1.1 && (int?)a["places"] >= AskMen.CountOfUnits, "battle-shaped.one-name: " + AskWhose + ": a wall by its name means its whole walk, twelve metres, with room for its " + AskMen.CountOfUnits + " archers (" + One(a) + ")");
                a = Asked("{'formation': 'infantry', 'do': 'shape', 'along': 'left wall', 'shape': 'line'}", 7000);
                AskCheck(a != null && Empty(a["why"]) && (int?)a["men"] == 20 && !Empty(a["waiting"]) && !Empty(a["no_room"]) && (int)a["waiting"] + (int)a["no_room"] == Math.Max(0, 20 - (int)a["places"]), "contract, numbers: " + AskWhose + ": twenty of its infantry there: whoever has no place waits or finds no ground (" + One(a) + ")");
                JObject half = Asked("{'formation': 'archers', 'do': 'shape', 'along': 'left wall', 'width': 6}", 7000);
                AskCheck(half != null && Empty(half["why"]) && Math.Abs((double)half["length"] - 6) < 1.1, "contract, width: " + AskWhose + ": only six metres of it (" + One(half) + ")");
                AskCheck(Calls.Count == 0, "battle-lieutenant.line-asked: " + AskWhose + ": and still nobody is ordered anywhere (" + All0(Calls) + ")");
            }

            /// <summary>In the game a new man has no place yet; these bare ones would all have the first of the front.</summary>
            private static void AskNoPlaceYet(Agent __instance) { if (__instance.Formation != null) return; var u = (IFormationUnit)__instance; u.FormationFileIndex = -1; u.FormationRankIndex = -1; }

            /// <summary>
            /// A line all along which another formation stands: a question for it is refused, with who stands there. The last part of all, for here the men get their places on the line as in the game, and that changes how the game
            /// places everybody from now on.
            /// </summary>
            private void TakenLine(Harmony h)
            {
                const string whole = "'do': 'shape', 'along': [[40, -40], [40, 40]], 'shape': 'line'}";
                h.Patch(AccessTools.PropertySetter(typeof(Agent), "Formation"), prefix: new HarmonyMethod(typeof(Field).GetMethod("AskNoPlaceYet", All)));
                var sizes = (float[])typeof(ManagedParameters).GetFields(All).First(f => f.FieldType == typeof(float[])).GetValue(ManagedParameters.Instance);   // how broad a man is
                sizes[(int)ManagedParametersEnum.BipedalRadius] = 0.38f;
                bool doors = ShapedDoors.Install();
                foreach (bool mine in new[] { true, false })
                {
                    _askMine = mine;
                    NoLines(); ShapedDoors.Clear();
                    if (mine) { _roomThere = true; Army(); } else Theirs();
                    if (!CanReckon("a line that is taken")) return;
                    if (mine) Give(Orders("{'formation': 'infantry', " + whole)); else Begins("{'wake': 1, 'orders': [{'formation': 'infantry', " + whole + "]}");
                    for (int i = 0; i < 60; i++) AskFrame();   // more than three seconds later it is no longer the same answer
                    BattleFormation row = mine ? Own(I) : Now1("infantry");
                    if (row?.Places == null || row.Waiting != 0)
                    {
                        _askOver.Add("~" + AskWhose + ", a line that is taken: the infantry doesn't stand along it on this bench, so nothing can be asked (" + (doors ? "" : "no doors: " + ShapedDoors.Fault + "; ") + (row == null ? "no row" : row.Places + " places, " + row.Waiting + " wait, for " + row.NoRoom + " no ground") + ")");
                        continue;
                    }
                    Calls.Clear();
                    JObject a = Asked("{'formation': 'archers', " + whole, 7000);
                    string why = (string)a?["why"] ?? "";
                    AskCheck(Regex.IsMatch(why, @"\binfantry\b") && Reckoned.All(f => Empty(a[f])) && Empty(a["name"]), "battle-shaped.taken-line: " + AskWhose + ": its twenty foot soldiers stand along the whole of a line: asked for its archers, it is refused with who stands there, and without numbers (" + One(a) + ")");
                    a = Asked("{'formation': 'infantry', " + whole, 7000);
                    AskCheck(a != null && Empty(a["why"]) && (int?)a["men"] == 20 && !Empty(a["places"]) && (int)a["places"] >= 20, "contract 7.10, another formation: " + AskWhose + ": asked for those who stand there themselves, it is answered (" + One(a) + ")");
                    a = Asked(Near.Replace("20, ", "70, "), 7000);
                    AskCheck(a != null && Empty(a["why"]) && !Empty(a["places"]) && (int)a["places"] >= AskMen.CountOfUnits, "contract 7.10, another formation: " + AskWhose + ": thirty metres farther on nobody stands: there the archers have room (" + One(a) + ")");
                    string archers = (mine ? "" : "their ") + R + " ";
                    AskCheck(!Calls.Any(c => c.StartsWith(archers)), "battle-lieutenant.line-asked: " + AskWhose + ": and the archers were ordered nowhere (" + All0(Calls.Where(c => c.StartsWith(archers))) + ")");
                }
                ShapedDoors.Clear();
            }

            private void ReckonsBefore()
            {
                AskField(false);
                if (!CanReckon("before the fight")) return;
                JObject a = WhileNobodyMoves(Near, "reckoned before the fight");
                AskCheck(a != null && Empty(a["why"]) && !Empty(a["places"]) && (int)a["places"] >= AskMen.CountOfUnits, "contract, the question: " + AskWhose + ": reckoned before the fight, too (" + One(a) + ")");
                AskCheck(a != null && Empty(a["why"]) && Empty(a["held_by"]), "contract, numbers: " + AskWhose + ": while the men are still being placed what the enemy holds of it isn't told (" + One(a) + ")");
                a = Asked(Near.Replace("'shape': 'line'", "'face': 'enemy'"), 7000);
                AskCheck(a != null && Empty(a["why"]) && !Empty(a["places"]) && (int)a["places"] >= AskMen.CountOfUnits, "battle-shaped.face-known: " + AskWhose + ": before the fight they may look towards the enemy: that word names no formation, and isn't refused (" + One(a) + ")");
                if (_askMine)   // what the next checks stand on: I place my men as the attacker, and of theirs I am told nothing
                {
                    List<BattleFormation> theirs = _lieutenant.Moment(true).Theirs;
                    AskCheck(!_lieutenant.Fight && _mine.Side == BattleSideEnum.Attacker && (theirs == null || theirs.Count == 0), "contract, while the game hides the enemy: I attack, the fight hasn't begun, and my lieutenant is told none of their formations (fight " + _lieutenant.Fight + ", " + _mine.Side + "; theirs: " + (theirs == null || theirs.Count == 0 ? "none" : string.Join(", ", theirs.Select(f => f.Name + " at " + (f.At == null ? "no place" : string.Join("/", f.At.Select(v => v.ToString("0", CultureInfo.InvariantCulture))))))) + ")");
                }
                // one of their formations, which nobody can see yet: refused, by its name
                foreach (var (named, order) in new[]
                {
                    ("to look at", Near.Replace("'shape': 'line'", "'face': 'their infantry'")), ("as a place of the line", Near.Replace("[20, -15]", "'their infantry'")), ("as a place behind it", Near.Replace("[20, -15]", "{'behind': 'their infantry', 'by': 10}"))
                })
                {
                    a = Asked(order, 7000);
                    AskCheck(((string)a?["why"] ?? "").IndexOf("their infantry", StringComparison.OrdinalIgnoreCase) >= 0 && Reckoned.All(f => Empty(a[f])), (_askMine ? "battle-lieutenant.hidden-enemy" : "battle-spots.may-know") + ": " + AskWhose + ": before the fight a question that names one of their formations " + named + " is refused, by its name and without numbers (" + One(a) + ")");
                }
                if (!_askMine) return;
                // the same in an order: refused by that name already now, and "enemy" isn't
                string Ordered(string order) { MySideTaken t = Give(Orders(order)); for (int i = 0; i < 20; i++) AskFrame(); return All0((t.Refused ?? new List<string>()).Concat(_lieutenant.Since() ?? new List<string>())); }
                _lieutenant.Since();
                string said = Ordered(Near.Replace("'shape': 'line'", "'face': 'their infantry'"));
                AskCheck(said.Contains("not given") && said.IndexOf("their infantry", StringComparison.OrdinalIgnoreCase) >= 0, "battle-shaped.face-known: before the fight an order that names one of their formations to look at is refused by that name (" + said + ")");
                said = Ordered(Near.Replace("'shape': 'line'", "'face': 'enemy'"));
                AskCheck(!said.Contains("not given"), "battle-shaped.face-known: and one that looks towards the enemy isn't refused (" + said + ")");
            }
        }
    }
}
