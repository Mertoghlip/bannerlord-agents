using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using BannerlordAgents.Battle;
using Newtonsoft.Json.Linq;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;
using Path = System.IO.Path;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// The unit battle-new-men (ontology/contracts/battle-new-men.md), the module's half: which way of new men holds in a battle, what a formation of either side has lost, in the moment, in a wake and in a written
        /// order's rule, and a strike that counts the fallen. The last part runs on the game's own types, in a domain of its own.
        /// Written from the entries and the contract alone, without seeing the code; each check begins with the id of the entry it tests, or with "contract".
        /// </summary>
        private static void BattleNewMenTests()
        {
            new NewMenBench().Run();
            string dir = Path.Combine(Environment.GetEnvironmentVariable("BANNERLORD_AGENTS_ROOT") is string r && r.Length > 0 ? r : Path.GetTempPath(), "new-men-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            AppDomain own = AppDomain.CreateDomain("new men", null, AppDomain.CurrentDomain.SetupInformation);
            try
            {
                var bench = (MyFormationsUnit)own.CreateInstanceAndUnwrap(typeof(MyFormationsUnit).Assembly.FullName, typeof(MyFormationsUnit).FullName);
                foreach (string line in bench.RunNewMen(dir)) Check(line[0] == '+', line.Substring(1));
            }
            finally { AppDomain.Unload(own); }
        }

        private sealed class NewMenBench
        {
            private static readonly BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

            public void Run()
            {
                foreach (Action part in new Action[] { WhichWay, WhichWayFound, InAbout, InAFormation, TheFunction, FunctionFaults, InTell, StrikeSetting, StrikeCounts, StrikeEnds, StrikeByChance, ChangeLines, OldChangeLines })
                    try { part(); }
                    catch (Exception e) { Check(false, "contract battle-new-men: " + part.Method.Name + " ran to its end without an exception (" + e.GetType().Name + ": " + e.Message + " " + (e.StackTrace ?? "").Split('\n').FirstOrDefault()?.Trim() + ")"); }
            }

            private static string N(double d) => d.ToString("0.####", CultureInfo.InvariantCulture);
            private static string Text(IEnumerable<string> lines) => lines == null ? "null" : lines.Any() ? string.Join(" / ", lines) : "nothing";

            // ---------- which way it is ----------

            public static class On { public static bool BehindFormations { get { return true; } } }
            public static class Off { public static bool BehindFormations { get { return false; } } }
            public static class Empty { public static int Something = 3; }
            public static class Throws { public static bool BehindFormations { get { throw new InvalidOperationException("not now"); } } }
            public static class ThrowsAtOnce { public static readonly int X = int.Parse("no number"); public static bool BehindFormations { get { return X >= 0 || true; } } }
            public static class Word { public static string BehindFormations { get { return "true"; } } }
            public static class Nothing { public static object BehindFormations { get { return null; } } }
            public static class OnlySet { public static bool BehindFormations { set { } } }
            public static class Hidden { internal static bool BehindFormations { get { return true; } } }
            public class OfOne { public bool BehindFormations { get { return true; } } }
            public static class Many<T> { public static bool BehindFormations { get { return true; } } }
            public static class Switch { public static bool Now; public static bool BehindFormations { get { return Now; } } }
            public static class OnStormOn { public static bool BehindFormations { get { return true; } } public static bool StormDefenders = true; }
            public static class OnStormOff { public static bool BehindFormations { get { return true; } } public static bool StormDefenders = false; }
            public static class OffStormOn { public static bool BehindFormations { get { return false; } } public static bool StormDefenders = true; }
            public static class ThrowsStormOn { public static bool BehindFormations { get { throw new InvalidOperationException("not now"); } } public static bool StormDefenders = true; }
            public static class OnStormWord { public static bool BehindFormations { get { return true; } } public static string StormDefenders = "off"; }

            private static string Asked(Func<string> way)
            {
                try { return way() ?? "null"; } catch (Exception e) { return "threw " + e.GetType().Name; }
            }

            private void WhichWay()
            {
                Check(BattleNewMen.Behind == "behind", "contract battle-new-men 1: the word is \"behind\" (" + BattleNewMen.Behind + ")");
                foreach (var (what, type, open, storm) in new (string, Type, string, string)[]
                {
                    ("the mod says yes", typeof(On), "behind", "behind"), ("it says no", typeof(Off), "null", "null"), ("there is no such type", null, "null", "null"), ("the type has no such member", typeof(Empty), "null", "null"),
                    ("asking it throws", typeof(Throws), "null", "null"), ("its type can't even begin", typeof(ThrowsAtOnce), "null", "null"), ("it is no yes or no but a word", typeof(Word), "null", "null"), ("it is nothing", typeof(Nothing), "null", "null"),
                    ("it can only be set", typeof(OnlySet), "null", "null"), ("it isn't public", typeof(Hidden), "null", "null"), ("it belongs to one object, not to the type", typeof(OfOne), "null", "null"), ("a type that isn't closed", typeof(Many<>), "null", "null"),
                    ("yes, and the defenders of a storm, too", typeof(OnStormOn), "behind", "behind"), ("yes, but not for the defenders of a storm", typeof(OnStormOff), "behind", "null"), ("no, though the defenders of a storm would", typeof(OffStormOn), "null", "null"), ("asking it throws, though the defenders of a storm would", typeof(ThrowsStormOn), "null", "null")
                })
                {
                    string a = Asked(() => BattleNewMen.Way(type)), b = Asked(() => BattleNewMen.Way(type, false)), c = Asked(() => BattleNewMen.Way(type, true));
                    Check(a == open && b == open, "battle-talk.new-men-way: " + what + ": in the open " + open + " (" + a + ", " + b + ")");
                    Check(c == storm, "battle-talk.new-men-way: " + what + ": in a storm " + storm + " (" + c + ")");
                }
                string word = Asked(() => BattleNewMen.Way(typeof(OnStormWord), true));
                Check(word == "null" || word == "behind", "contract battle-new-men 1: a StormDefenders that is no yes or no: nothing is thrown (" + word + ")");
                Switch.Now = true; string first = Asked(() => BattleNewMen.Way(typeof(Switch)));
                Switch.Now = false; string second = Asked(() => BattleNewMen.Way(typeof(Switch)));
                Switch.Now = true; string third = Asked(() => BattleNewMen.Way(typeof(Switch)));
                Check(first == "behind" && second == "null" && third == "behind", "battle-talk.new-men-way: switched off and on again between two battles: each time as it stands then (" + first + ", " + second + ", " + third + ")");
            }

            private void WhichWayFound()
            {
                bool there = AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == "TFAOMFixes");
                string open = Asked(() => BattleNewMen.Way(false)), inStorm = Asked(() => BattleNewMen.Way(true));
                Check(!there && open == "null" && inStorm == "null", "battle-talk.new-men-way: my mod isn't there: the old way, in the open and in a storm (" + open + ", " + inStorm + (there ? "; it is there" : "") + ")");
                NewMenMod.Make();
                foreach (var (says, defenders, a, b) in new[] { (true, true, "behind", "behind"), (true, false, "behind", "null"), (false, true, "null", "null"), (false, false, "null", "null"), (true, true, "behind", "behind") })
                {
                    NewMenMod.Says(says, defenders);
                    open = Asked(() => BattleNewMen.Way(false)); inStorm = Asked(() => BattleNewMen.Way(true));
                    Check(open == a && inStorm == b, "battle-talk.new-men-way: my mod is there and says " + (says ? "yes" : "no") + ", for the defenders of a storm " + (defenders ? "yes" : "no") + ": " + a + " in the open, " + b + " in a storm (" + open + ", " + inStorm + ")");
                }
                NewMenMod.Says(false);
            }

            /// <summary>A wake as it goes to the battle room.</summary>
            private static JObject Sent(BattleAbout about, params BattleFormation[] theirs)
            {
                string root = Path.Combine(Environment.GetEnvironmentVariable("BANNERLORD_AGENTS_ROOT") is string r && r.Length > 0 ? r : Path.GetTempPath(), "new-men-sent-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                Directory.CreateDirectory(Path.Combine(root, "20261226-204600"));
                File.WriteAllText(Path.Combine(root, "room.json"), "{}");
                var c = new BattleChannel("20261226-204600", "", 15, root, "");
                c.Send(new BattleWake { N = 1, Battle = "20261226-204600", Kind = "fight", Asks = "orders", About = about, Moment = new BattleMoment { T = 5, Own = new List<BattleFormation>(), Theirs = theirs.ToList() } });
                string file = null;
                for (int i = 0; i < 200 && file == null; i++) { file = Directory.GetFiles(root, "wake-*.json", SearchOption.AllDirectories).FirstOrDefault(); if (file == null) System.Threading.Thread.Sleep(10); }
                c.Close();
                return JObject.Parse(File.ReadAllText(file ?? throw new FileNotFoundException("no wake was written")));
            }
            private static bool None(JToken t) => t == null || t.Type == JTokenType.Null;

            private void InAbout()
            {
                JToken with = Sent(new BattleAbout { Kind = "field battle", NewMen = BattleNewMen.Behind })["about"], without = Sent(new BattleAbout { Kind = "field battle" })["about"];
                Check((string)with["new_men"] == "behind", "contract battle-new-men 1: what the battle room is told of the battle holds new_men: behind (" + with["new_men"] + ")");
                Check(None(without["new_men"]), "contract battle-new-men 1: and in the old way it is left out (" + without["new_men"] + ")");
            }

            // ---------- a field ----------

            private static BattleFormation F(string name, int men, double ahead, int? losses = null, double facing = 1) => new BattleFormation
            {
                Name = name, Kind = name.Contains("archers") ? "archers" : name.Contains("cavalry") ? "cavalry" : "infantry", Men = men, Had = name.StartsWith("their") ? (int?)null : men, At = new[] { ahead, 0.0 }, Map = new[] { ahead, 0.0 }, Facing = new[] { facing, 0.0 }, Heading = new[] { facing, 0.0 },
                Width = 40, Depth = 6, Speed = 0, Shape = "line", Contact = new List<string>(), Losses = losses
            };
            private static BattleMoment Field(double t, Action<BattleMoment> change = null)
            {
                var m = new BattleMoment
                {
                    T = t, Own = new List<BattleFormation> { F("infantry", 400, 0, 125), F("archers", 90, -40, 0) }, General = new BattleGeneral { Name = "Zaya", At = new[] { -60.0, 0 }, Map = new[] { -60.0, 0 } },
                    Theirs = new List<BattleFormation> { F("their infantry", 300, 80, 37, -1), F("their archers", 120, 140, null, -1), F("their cavalry", 60, 200, 0, -1) }
                };
                change?.Invoke(m);
                return m;
            }
            private static BattleFormation Of(BattleMoment m, string name) => m.Own.Concat(m.Theirs).First(f => f.Name == name);

            private void InAFormation()
            {
                JToken all = Sent(null, F("their infantry", 300, 80, 60), F("their archers", 300, 80), F("their cavalry", 300, 80, 0))["moment"]["theirs"], f = all[0], none = all[1], zero = all[2];
                Check((int?)f["losses"] == 60 && (int?)zero["losses"] == 0, "contract battle-new-men 3: a formation's losses go to the battle room as \"losses\", also when they are 0 (" + f["losses"] + ", " + zero["losses"] + ")");
                Check(None(none["losses"]), "contract battle-new-men 3: not known: left out, and no number (" + none["losses"] + ")");
            }

            // ---------- losses(x) in a rule ----------

            private static BattleOrder Order(string target = null, string whom = null, Dictionary<string, double> settings = null, string rules = "probe") => new BattleOrder { Formation = "infantry", Do = "rules", Rules = rules, Target = target, Whom = whom, Settings = settings };
            /// <summary>What a rule makes of this expression at a look: filled into the words of a call.</summary>
            private static string Value(string e, BattleMoment m, BattleOrder o, string say = null)
            {
                string json = ("{'name':'probe','start':'a','steps':{'a':{'rules':[{'if':'" + (say ?? "true") + "','call':'" + (say == null ? "{" + e + "}" : "yes") + "'},{'if':'false','end':true}]}}}").Replace('\'', '"');
                BattleWritten w = BattleWritten.Read(json, out List<string> faults);
                if (w == null || faults.Count > 0) return "faults: " + Text(faults);
                BattleRunner r = BattleRunner.Start(w, o, m, out string refused);
                if (r == null) return "refused: " + refused;
                List<string> calls = r.Look(m, false).Calls;
                m.T += 0.5;
                calls = calls.Concat(r.Look(m, false).Calls).ToList();
                return calls.FirstOrDefault() ?? "no call";
            }
            private static bool Holds(string e, BattleMoment m, BattleOrder o) => Value(null, m, o, e) == "yes";

            private void TheFunction()
            {
                foreach (var (what, e, order, value) in new (string, string, BattleOrder, int)[]
                {
                    ("of theirs", "losses(target)", Order("their infantry"), 37), ("of theirs that has lost nobody", "losses(target)", Order("their cavalry"), 0), ("of the nearest", "losses(nearest)", Order(), 37), ("of its own", "losses(whom)", Order(whom: "infantry"), 125),
                    ("of another of its own", "losses(whom)", Order(whom: "archers"), 0), ("in a sum", "losses(target) + losses(whom)", Order("their infantry", "infantry"), 162)
                })
                    Check(Holds(e + " == " + value, Field(100), order) && !Holds(e + " == " + (value + 1), Field(100), order), "battle-written.lost-of-theirs: " + what + ": " + e + " is " + value + " (" + Value(e, Field(100), order) + ")");
                Check(Holds("losses(target) == none", Field(100), Order("their archers")) && !Holds("losses(target) >= 0", Field(100), Order("their archers")), "contract battle-new-men 3: not known: none, and no comparison with it is true (" + Value("losses(target)", Field(100), Order("their archers")) + ")");
                Check(Holds("losses(5) == none", Field(100), Order()), "contract battle-new-men 3: a number where a formation belongs: none, as for the others");
                // it goes during the order: once it is gone, everything of it is none
                foreach (bool stays in new[] { true, false })
                {
                    BattleWritten w = BattleWritten.Read("{'name':'probe','start':'a','steps':{'a':{'rules':[{'if':'gone(target) and losses(target) == none','call':'none'},{'if':'losses(target) >= 0','call':'{losses(target)}','again':1},{'if':'false','end':true}]}}}".Replace(",'again':1", "").Replace('\'', '"'), out List<string> faults);
                    BattleMoment m = Field(100);
                    BattleRunner r = w == null ? null : BattleRunner.Start(w, Order("their infantry"), m, out _);
                    var calls = new List<string>();
                    if (r != null) for (int i = 0; i < 6; i++) { if (i >= 3) { if (stays) { Of(m, "their infantry").Men = 0; } else m.Theirs.RemoveAll(x => x.Name == "their infantry"); } calls.AddRange(r.Look(m, false).Calls); m.T += 0.5; }
                    Check(calls.SequenceEqual(new[] { "37", "none" }), "contract battle-new-men 3: a formation that is gone (" + (stays ? "0 men" : "no longer there") + "): none, as for the others (" + Text(calls) + "; faults " + Text(faults) + ")");
                }
                // men(x) stays what it was
                Check(Holds("men(target) == 300", Field(100), Order("their infantry")), "contract battle-new-men 3: men(x) still says who stands there (" + Value("men(target)", Field(100), Order("their infantry")) + ")");
            }

            private void FunctionFaults()
            {
                List<string> Faults(string e, string more = "")
                {
                    BattleWritten w = BattleWritten.Read(("{'name':'probe'," + more + "'start':'a','steps':{'a':{'rules':[{'if':'" + e + "','end':true}]}}}").Replace('\'', '"'), out List<string> f);
                    return w == null && f.Count == 0 ? new List<string> { "null without a fault" } : f;
                }
                foreach (string bad in new[] { "losses() > 3", "losses(target, whom) > 3" }) Check(Faults(bad).Count > 0, "contract battle-runner: " + bad + ": the wrong number of values is a fault (" + Text(Faults(bad)) + ")");
                Check(Faults("losses(target) > 3").Count == 0, "battle-written.lost-of-theirs: losses(target) is read without a fault (" + Text(Faults("losses(target) > 3")) + ")");
                List<string> setting = Faults("losses(target) > losses", "'settings':{'losses':{'value':30,'min':5,'max':90,'says':'men'}},"), kept = Faults("losses(target) > losses", "'init':{'losses':'losses(target)'},");
                Check(setting.Count == 0 && kept.Count == 0, "battle-written.every-word: a setting, or something it remembers, may be called losses, as with the other functions (" + Text(setting) + "; " + Text(kept) + ")");
            }

            private void InTell()
            {
                BattleTell Tell(string when, out string fault) => BattleWatch.Read(new JObject { ["when"] = when, ["say"] = "now" }, out fault);
                foreach (var (when, may) in new[] { ("losses('their infantry') >= 37", true), ("losses('their infantry') >= 38", false), ("losses('infantry') == 125", true), ("losses('their cavalry') == 0", true), ("losses('their archers') >= 0", false), ("losses('their archers') == none", true), ("losses('wombats') >= 0", false) })
                {
                    var w = new BattleWatch();
                    BattleTell t = Tell(when, out string fault);
                    Check(t != null && fault == null, "contract battle-new-men 3: a condition of \"tell\" may ask " + when + " (" + (fault ?? "read") + ")");
                    if (t == null) continue;
                    w.Add(t, 0);
                    List<string> told = w.Look(Field(50)) ?? new List<string>();
                    Check(told.Count == (may ? 1 : 0), "battle-written.lost-of-theirs: tell me when " + when + ": " + (may ? "it is so" : "it isn't so") + " (" + Text(told) + ")");
                }
                // new men fill it up: their number stays, and I am told all the same, once
                var watch = new BattleWatch();
                BattleTell lost = Tell("losses('their infantry') >= 60", out _), fewer = Tell("men('their infantry') < 280", out _);
                if (lost == null || fewer == null) return;
                watch.Add(lost, 0);
                var at = new List<int>();
                for (int i = 1; i <= 60; i++) if ((watch.Look(Field(i, m => Of(m, "their infantry").Losses = i)) ?? new List<string>()).Count > 0) at.Add(i);
                Check(at.SequenceEqual(new[] { 60 }), "battle-lieutenant.sees-their-losses: each of theirs who falls is replaced; at the sixtieth I am told, once (" + Text(at.Select(x => "" + x)) + ")");
                Check((watch.Look(Field(61, m => Of(m, "their infantry").Losses = 61)) ?? new List<string>()).Count == 0, "battle-lieutenant.tell-me: and not again");
            }

            // ---------- the strike ----------

            private const string Strike = "strike", Says = "the share of the men it had at the start at which the target counts as beaten, counted by the men it has lost, not by those who have joined it";

            private void StrikeSetting()
            {
                BattleWritten w = BattleWritten.Ours(Strike);
                BattleSetting s = null, time = null;
                bool there = w?.Settings != null && w.Settings.TryGetValue("beaten", out s);
                Check(there && s.Value == 0.5 && s.Min == 0 && s.Max == 0.95, "battle-written.strike-beaten: 0.5, from 0 to 0.95 (" + (there ? N(s.Value) + ", " + N(s.Min) + " to " + N(s.Max) : "missing") + ")");
                Check(there && s.Says?.Trim().TrimEnd('.') == Says, "contract battle-new-men 3: what the setting says (" + s?.Says + ")");
                Check(w?.Settings != null && w.Settings.TryGetValue("time", out time) && time.Value == 60, "contract battle-new-men 3: the time stays 60 s (" + (time == null ? "missing" : N(time.Value)) + ")");
            }

            /// <summary>A strike on a target of which each look gives its men and its losses. When it turned back: the look, or -1; and what it did then.</summary>
            private static int Turns(int looks, Func<int, (int men, int? lost)> target, Dictionary<string, double> settings, out string what, Action<int, BattleMoment> more = null)
            {
                BattleMoment At(int i)
                {
                    var (men, lost) = target(i);
                    return Field(1000 + i * 0.5, m => { BattleFormation t = Of(m, "their infantry"); t.Men = men; t.Losses = lost; t.At = new[] { 20.0, 0 }; t.Map = new[] { 20.0, 0 }; more?.Invoke(i, m); });
                }
                what = null;
                BattleRunner r = BattleRunner.Start(BattleWritten.Ours(Strike), Order("their infantry", settings: settings, rules: Strike), At(0), out string refused);
                if (r == null) { what = "refused: " + refused; return -2; }
                bool charged = false;
                for (int i = 0; i <= looks; i++)
                {
                    BattleRun run = r.Look(At(i), false);
                    if (run.Give != null && string.Equals(run.Give.Do, "charge", StringComparison.OrdinalIgnoreCase)) { charged = true; continue; }
                    if (run.Give != null || run.Ended != null) { what = (charged ? "" : "it never charged; ") + (run.Give?.Do ?? "ended: " + run.Ended); return i; }
                }
                what = charged ? "it still charges" : "it never charged";
                return -1;
            }
            private static Dictionary<string, double> Set(double beaten, double? time = null) { var s = new Dictionary<string, double> { ["beaten"] = beaten }; if (time != null) s["time"] = time.Value; return s; }

            private void StrikeCounts()
            {
                const string id = "battle-written.strike-beaten: ";
                // a hundred men; one falls at each look
                foreach (var (what, men, from) in new (string, Func<int, int>, int)[]
                {
                    ("each who falls is replaced at once", i => 100, 0), ("nobody joins", i => 100 - i, 0), ("two join for each who falls", i => 100 + i, 0), ("they come in stacks of twenty", i => 100 - i % 20, 0), ("three hundred join at once, when ten have fallen", i => i < 10 ? 100 - i : 400 - i, 0),
                    ("it had lost 37 when the strike began", i => 100, 37), ("it had lost 900 when the strike began", i => 100, 900)
                })
                {
                    int at = Turns(110, i => (men(i), from + i), null, out string how);
                    Check(at == 50, id + "a target of 100 men: " + what + ": the strike ends when 50 are lost, neither earlier nor later (" + (at < 0 ? how : "at " + at + " lost, " + how) + ")");
                }
                foreach (var (beaten, lost) in new[] { (0.75, 25), (0.8, 20), (0.9, 10), (0.25, 75), (0.0, 100) })
                {
                    int at = Turns(118, i => (100, 12 + i), Set(beaten), out string how);
                    Check(at == lost, id + "beaten " + N(beaten) + " and each who falls is replaced: it ends when " + lost + " of 100 are lost (" + (at < 0 ? how : "at " + at + " lost, " + how) + ")");
                }
                // "at least": the last one makes it, and one fewer doesn't
                int still = Turns(100, i => (100, Math.Min(i, 49)), null, out string s49), done = Turns(100, i => (100, Math.Min(i, 50)), null, out _);
                Check(still < 0 || still * 0.5 >= 60 - 1e-9 && still > 100, id + "49 of 100 lost, and no more: not beaten (" + s49 + ", " + still + ")");
                Check(done == 50, id + "50 of 100 lost: beaten (" + done + ")");
                int odd = Turns(60, i => (3, i / 10), null, out string three);
                Check(odd == 20, id + "a target of three men: at the second who falls, for one is less than half (" + odd + ", " + three + ")");
                int jump = Turns(60, i => (100, i < 7 ? 0 : 80), null, out string all);
                Check(jump == 7, id + "eighty fall between two looks: at that look (" + jump + ", " + all + ")");
            }

            private void StrikeEnds()
            {
                const string id = "battle-written.strike: ";
                int moved = Turns(130, i => (i < 10 ? 100 : 20, 0), null, out string how);
                Check(moved >= 120 && moved <= 122, "battle-written.strike-beaten: eighty men are moved out of the target and nobody falls: it isn't beaten, the strike goes on for its 60 s (" + (moved < 0 ? how : "turned at " + N(moved * 0.5) + " s, " + how) + ")");
                int grows = Turns(130, i => (100 + 5 * i, i / 10), null, out how);
                Check(grows >= 120 && grows <= 122, id + "one of its men falls in ten looks: after 60 s the time is up (" + (grows < 0 ? how : N(grows * 0.5) + " s, " + how) + ")");
                int shorter = Turns(130, i => (100, 0), Set(0.5, 20), out how);
                Check(shorter >= 40 && shorter <= 42, id + "with time 20 after 20 s (" + (shorter < 0 ? how : N(shorter * 0.5) + " s, " + how) + ")");
                int gone = Turns(130, i => (i < 9 ? 100 : 0, i), null, out how), away = Turns(130, i => (100, i), null, out string how2, (i, m) => { if (i >= 9) m.Theirs.RemoveAll(f => f.Name == "their infantry"); });
                Check(gone == 9 && away == 9, id + "the target is gone: at once, however few it had lost (" + gone + ", " + how + "; " + away + ", " + how2 + ")");
                int unknown = Turns(130, i => (100, null), null, out how);
                Check(unknown >= 120 && unknown <= 122, "contract battle-new-men 3: how many it has lost isn't known: none counts as beaten, the time ends it (" + (unknown < 0 ? how : N(unknown * 0.5) + " s, " + how) + ")");
            }

            private void StrikeByChance()
            {
                double most = BattleWritten.Ours(Strike)?.Settings != null && BattleWritten.Ours(Strike).Settings.TryGetValue("time", out BattleSetting t) ? t.Max : 60;
                int looks = (int)Math.Min(400, most * 2 - 2);
                var r = new Random(20261230);
                var wrong = new List<string>();
                int beatenIn = 0, tried = 0;
                for (int k = 0; k < 400; k++)
                {
                    int men = r.Next(1, 600), from = r.Next(0, 2) == 0 ? 0 : r.Next(0, 1500), now = men, lost = from;
                    double beaten = r.Next(0, 96) / 100.0, need = (1 - beaten) * men;
                    if (Math.Abs(need - Math.Round(need)) < 1e-6 && beaten != 0.5 && beaten != 0.75 && beaten != 0.25) continue;
                    var way = new List<(int, int?)> { (now, lost) };
                    int fall = r.Next(1, 12), want = -1;
                    for (int i = 1; i <= looks; i++)
                    {
                        int falls = Math.Min(now, r.Next(0, fall)), joins = r.Next(0, 4) == 0 ? r.Next(0, 41) : 0;
                        now = Math.Max(1, now - falls + joins); lost += falls;
                        way.Add((now, lost));
                        if (want < 0 && lost - from >= need) want = i;
                    }
                    int at = Turns(looks, i => way[i], Set(beaten, most), out string how);
                    tried++;
                    if (want >= 0) beatenIn++;
                    if (at != want && !(want < 0 && at >= looks - 1)) wrong.Add("case " + k + ": " + men + " men, beaten " + N(beaten) + ": at look " + at + ", expected " + want + " (" + how + ")");
                }
                Check(wrong.Count == 0 && beatenIn > 50 && tried > 200, "battle-written.strike-beaten: " + tried + " strikes by chance, men fall and others join, " + beatenIn + " of them beaten within the time: each ends at the first look at which as many are lost as the share says (" + wrong.Count + " wrong; " + Text(wrong.Take(3)) + ")");
            }

            // ---------- what has changed ----------

            /// <summary>The lines on what has changed, in either way. The contract names no door for it: a further parameter of Changes, or something in the moment.</summary>
            internal static List<string> Changes(BattleMoment before, BattleMoment now, bool behind, out string door)
            {
                MethodInfo m = typeof(BattleDesk).GetMethods(All).Where(x => x.Name == "Changes" && x.GetParameters().Length >= 2 && x.GetParameters().Take(2).All(p => p.ParameterType == typeof(BattleMoment))).OrderByDescending(x => x.GetParameters().Length).FirstOrDefault();
                door = null;
                if (m == null) return null;
                ParameterInfo[] ps = m.GetParameters();
                object[] given = { before, now };
                foreach (ParameterInfo p in ps.Skip(2))
                {
                    object v = p.HasDefaultValue ? p.DefaultValue : p.ParameterType.IsValueType ? Activator.CreateInstance(p.ParameterType) : null;
                    if (p.ParameterType == typeof(bool) && ps.Length == 3 || p.Name.IndexOf("new", StringComparison.OrdinalIgnoreCase) >= 0 || p.Name.IndexOf("behind", StringComparison.OrdinalIgnoreCase) >= 0) { v = p.ParameterType == typeof(bool) ? (object)behind : behind ? BattleNewMen.Behind : null; door = "Changes(..., " + p.Name + ")"; }
                    given = given.Concat(new[] { v }).ToArray();
                }
                if (door == null)
                    foreach (BattleMoment b in new[] { before, now })
                        foreach (MemberInfo f in typeof(BattleMoment).GetMembers(All).Where(x => (x is FieldInfo || x is PropertyInfo) && !x.Name.Contains("<") && !x.Name.EndsWith("NewMenAt") && (x.Name.Contains("NewMen") || x.Name.Contains("Behind"))))
                        {
                            Type of = (f as FieldInfo)?.FieldType ?? ((PropertyInfo)f).PropertyType;
                            object v = of == typeof(bool) ? (object)behind : of == typeof(string) ? behind ? BattleNewMen.Behind : null : null;
                            if (f is FieldInfo field) field.SetValue(b, v); else ((PropertyInfo)f).SetValue(b, v);
                            door = "BattleMoment." + f.Name;
                        }
                return (List<string>)m.Invoke(m.IsStatic ? null : new BattleDesk(20, 120, 60, 0.25), given) ?? new List<string>();
            }

            private static BattleMoment Now(double t, int men, int? lost, int own = 400) => Field(t, m => { BattleFormation f = Of(m, "their infantry"); f.Men = men; f.Losses = lost; Of(m, "infantry").Men = own; });

            private void ChangeLines()
            {
                const string id = "battle-talk.their-losses: ";
                List<string> c = Changes(Now(10, 112, 0), Now(40, 110, 60), true, out string door);
                Check(door != null, "contract battle-new-men 2: these checks found how the lines on what has changed are asked for in the new way (" + (door ?? "neither a parameter of BattleDesk.Changes nor anything in BattleMoment; it is tried in the wakes, on the game's own types") + ")");
                if (door == null) return;
                Check(c.SequenceEqual(new[] { "their infantry: 60 men lost, 58 joined (110 now)" }), id + "sixty of theirs fell, 58 joined, 110 stand there now: told in the contract's words, in one line (" + Text(c) + ")");
                c = Changes(Now(10, 112, 840), Now(40, 110, 900), true, out _);
                Check(c.SequenceEqual(new[] { "their infantry: 60 men lost, 58 joined (110 now)" }), id + "counted since the last wake, not since the battle began (" + Text(c) + ")");
                c = Changes(Now(10, 112, 0), Now(40, 52, 60), true, out _);
                Check(c.SequenceEqual(new[] { "their infantry: 60 men lost (52 now)" }), id + "nobody joined: without that part (" + Text(c) + ")");
                c = Changes(Now(10, 112, 5), Now(40, 112, 65), true, out _);
                Check(c.SequenceEqual(new[] { "their infantry: 60 men lost, 60 joined (112 now)" }), id + "as many joined as fell: their number is the same, and it is told all the same (" + Text(c) + ")");
                c = Changes(Now(10, 112, 5), Now(40, 252, 65), true, out _);
                Check(c.SequenceEqual(new[] { "their infantry: 60 men lost, 200 joined (252 now)" }), id + "more joined than fell (" + Text(c) + ")");
                c = Changes(Now(10, 112, 5), Now(40, 112, 5), true, out _);
                Check(c.Count == 0, id + "nobody fell and nobody came: no line (" + Text(c) + ")");
                c = Changes(Now(10, 112, 5), Now(40, 142, 5), true, out _);
                Check(!c.Any(l => l.Contains("lost")), id + "thirty joined and nobody fell: no word of losses (" + Text(c) + ")");
                c = Changes(Now(10, 112, 5), Now(40, 40, 15), true, out _);
                Check(c.Count == 1 && c[0].StartsWith("their infantry: 10 men lost") && c[0].Contains("40 now") && !c[0].Contains("joined") && !c[0].Contains("-"), id + "ten fell and 62 were moved elsewhere: ten lost, and nobody joined, least of all fewer than none (" + Text(c) + ")");
                foreach (var (a, b) in new (int?, int?)[] { (null, 60), (60, null), (null, null) })
                {
                    c = Changes(Now(10, 112, a), Now(40, 90, b), true, out _);
                    Check(c != null && !c.Any(l => l.Contains("null") || l.Contains("-")), "contract battle-new-men 2: how many it has lost isn't known at one of the two wakes: no word of the code and no number below 0 (" + Text(c) + ")");
                }
            }

            private void OldChangeLines()
            {
                foreach (var (men, lost) in new[] { (110, 60), (52, 60), (112, 0), (142, 0), (40, 10), (0, 112) })
                {
                    List<string> with = Changes(Now(10, 112, 0), Now(40, men, lost), false, out _), without = Changes(Now(10, 112, null), Now(40, men, null), false, out _), plain = BattleDesk.Changes(Now(10, 112, 0), Now(40, men, lost));
                    Check(with.SequenceEqual(without), "contract battle-new-men 2: the old way: 112 men, then " + men + ", " + lost + " lost: the lines are the same as without that number (" + Text(with) + "; " + Text(without) + ")");
                    if (men != 0) Check(!with.Any(l => l.Contains(" lost")) && plain != null, "contract battle-new-men 2: the old way: and no word of how many it lost (" + Text(with) + ")");
                }
                foreach (int own in new[] { 380, 400, 430 })
                {
                    List<string> a = Changes(Now(10, 112, 0), Now(40, 112, 0, own), true, out string door), b = Changes(Now(10, 112, 0), Now(40, 112, 0, own), false, out _);
                    if (door != null) Check(a.SequenceEqual(b), "contract battle-new-men 2: what is told of its own formations is the same in either way, " + own + " men (" + Text(a) + "; " + Text(b) + ")");
                }
            }
        }
    }

    /// <summary>My mod itself, as far as this is about it: an assembly TFAOMFixes with the type NewMen, made here, in the domain that asks for it.</summary>
    internal static class NewMenMod
    {
        private static FieldInfo _behind, _storm;
        internal static void Make()
        {
            if (_behind != null) return;
            AssemblyBuilder a = AppDomain.CurrentDomain.DefineDynamicAssembly(new AssemblyName("TFAOMFixes"), AssemblyBuilderAccess.Run);
            TypeBuilder t = a.DefineDynamicModule("TFAOMFixes").DefineType("TFAOMFixes.NewMen", TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed);
            FieldBuilder f = t.DefineField("Word", typeof(bool), FieldAttributes.Public | FieldAttributes.Static);
            t.DefineField("StormDefenders", typeof(bool), FieldAttributes.Public | FieldAttributes.Static);
            MethodBuilder get = t.DefineMethod("get_BehindFormations", MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.SpecialName, typeof(bool), Type.EmptyTypes);
            ILGenerator il = get.GetILGenerator();
            il.Emit(OpCodes.Ldsfld, f); il.Emit(OpCodes.Ret);
            t.DefineProperty("BehindFormations", PropertyAttributes.None, typeof(bool), null).SetGetMethod(get);
            Type made = t.CreateType();
            AppDomain.CurrentDomain.AssemblyResolve += (s, e) => new AssemblyName(e.Name).Name == "TFAOMFixes" ? made.Assembly : null;
            _behind = made.GetField("Word"); _storm = made.GetField("StormDefenders");
        }
        internal static void Says(bool behind, bool storm = true) { _behind.SetValue(null, behind); _storm.SetValue(null, storm); }
    }

    internal sealed partial class MyFormationsUnit
    {
        public string[] RunNewMen(string dir)
        {
            InstalledGame.Find();
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            GoNewMen(dir);
            return _lines.ToArray();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void GoNewMen(string dir)
        {
            try { new Field(Check, dir).RunNewMen(); }
            catch (Exception e) { Check(false, "contract battle-new-men: it could be tried on the game's own types (" + (e.InnerException ?? e).ToString().Replace("\r\n", " | ") + ")"); }
        }

        private sealed partial class Field
        {
            private static bool _behind;
            private static void NewWay(BattleAbout __instance) { if (_behind) __instance.NewMen = BattleNewMen.Behind; }

            public void RunNewMen()
            {
                NewMenMod.Make();
                TheirsReady();
                new HarmonyLib.Harmony("smoketest.new-men").Patch(typeof(BattleAbout).GetConstructor(All, null, Type.EmptyTypes, null), postfix: new HarmonyLib.HarmonyMethod(typeof(Field).GetMethod("NewWay", All)));
                foreach (var (part, name) in new (Action, string)[] { (() => WhatIsLost(true), "WhatIsLost, new way"), (() => WhatIsLost(false), "WhatIsLost, old way"), (LostInTheWave, "LostInTheWave"), (WhereTheyCome, "WhereTheyCome"), (InItsWakes, "InItsWakes"), (MineSees, "MineSees") })
                    try { part(); }
                    catch (Exception e) { _check(false, "contract battle-new-men: " + name + " ran to its end without an exception (" + (e.InnerException ?? e).ToString().Replace("\r\n", " | ") + ")"); }
                    finally { _behind = false; }
            }

            /// <summary>A battle with the enemy's agent, in the way of new men named.</summary>
            private void TheirsIn(bool behind, Action castle = null, bool holds = false)
            {
                _behind = behind;
                NewMenMod.Says(behind);
                try { Theirs(castle, holds); } finally { _behind = false; }
                foreach (FieldInfo f in typeof(BattleAgent).GetFields(All).Where(x => x.FieldType == typeof(BattleAbout))) if (f.GetValue(_agent) is BattleAbout a) a.NewMen = behind ? BattleNewMen.Behind : null;   // should the word above not have reached it
            }
            private const string Hold = "{'wake': 1, 'orders': [{'formation': 'infantry', 'do': 'stop', 'why': 'hold'}, {'formation': 'archers', 'do': 'stop', 'why': 'hold'}]}";
            private BattleMoment Sees() => FieldOf().Moment(true, true, null);
            private static BattleFormation At(List<BattleFormation> all, FormationClass k) => all.FirstOrDefault(f => f.Slot == (int)k);
            private static string Told(BattleFormation f) => f == null ? "not there" : f.Name + " " + f.Men + " men, losses " + (f.Losses?.ToString() ?? "not known") + ", fallen " + f.Fallen + ", fled " + f.Fled;
            private void Flees(Agent a) => Quietly(() => { _agent.OnAgentFleeing(a); a.Formation = null; });
            /// <summary>He has run off the field: the game takes him away.</summary>
            private void OffTheField(Agent a, MissionLogic told) => Quietly(() =>
            {
                StateOf(a, AgentState.Routed);
                told.OnAgentRemoved(a, null, AgentState.Routed, default(KillingBlow));
                foreach (var (o, list) in new (object, string)[] { (_m, "_activeAgents"), (a.Team, "_activeAgents") }) ((System.Collections.IList)Of(o.GetType(), list).GetValue(o)).Remove(a);
                a.Formation = null;
            });

            private void WhatIsLost(bool behind)
            {
                string way = behind ? "the new way: " : "the old way: ";
                const string id = "battle-written.lost-of-theirs: ";
                TheirsIn(behind);
                Begins(Hold);
                BattleMoment m = Sees();
                _check(At(m.Own, I)?.Losses == 0 && At(m.Theirs, I)?.Losses == 0 && At(m.Theirs, R)?.Losses == 0, id + way + "nobody has fallen: 0, on both sides (" + Told(At(m.Own, I)) + "; " + Told(At(m.Theirs, I)) + ")");
                Agent mine = _mine.ActiveAgents.First(a => a.Formation == F(FormationClass.Cavalry)), his = MenOf(_theirs.GetFormation(R)).First();
                Agent[] its = MenOf(_theirs.GetFormation(I)).ToArray(), ours = MenOf(F(I)).Where(a => a != _me).ToArray();
                for (int i = 0; i < 3; i++) Fell(its[i], mine);
                for (int i = 0; i < 4; i++) Fell(ours[i], his);
                Flees(its[3]); Flees(its[4]); Flees(ours[4]); Flees(ours[5]);
                OffTheField(its[4], _agent); OffTheField(ours[5], _agent);
                m = Sees();
                BattleFormation own = At(m.Own, I), theirs = At(m.Theirs, I);
                _check(own?.Losses == 5 || own?.Losses == 4, id + way + "three of its infantry fell, one got off the field and one still runs: four or five lost (" + Told(own) + ")");
                _check(theirs?.Losses == 5 || theirs?.Losses == 6, "battle-talk.their-losses: " + way + "four of mine fell, one got off the field and one still runs: five or six lost (" + Told(theirs) + ")");
                _check(At(m.Own, R)?.Losses == 0 && At(m.Theirs, R)?.Losses == 0 && At(m.Theirs, FormationClass.Cavalry)?.Losses == 0, id + way + "and the others nobody (" + string.Join("; ", m.Own.Concat(m.Theirs).Select(Told)) + ")");
                Fell(its[3], mine); Fell(ours[4], his);
                m = Sees();
                _check(At(m.Own, I)?.Losses == 5 && At(m.Theirs, I)?.Losses == 6, id + way + "one who ran is struck down on the way, on either side: he counts once (" + Told(At(m.Own, I)) + "; " + Told(At(m.Theirs, I)) + ")");
                Quietly(() => { for (int i = 0; i < 6; i++) { Man(_theirs, FormationClass.Infantry, 205 + i, 10).Formation = _theirs.GetFormation(I); Man(_mine, FormationClass.Infantry, 5 + i, -10).Formation = F(I); } });
                Beats(10);
                m = Sees();
                _check(At(m.Own, I)?.Losses == 5 && At(m.Theirs, I)?.Losses == 6 && At(m.Own, I).Men == 21, id + way + "six new men join on either side: the losses stay (" + Told(At(m.Own, I)) + "; " + Told(At(m.Theirs, I)) + ")");
                // moved to another formation: nobody is lost by it, and whoever falls then is lost to the new one
                Quietly(() => { for (int i = 10; i < 13; i++) { its[i].Formation = _theirs.GetFormation(R); ours[i].Formation = F(R); } });
                Beats(10);
                m = Sees();
                _check(At(m.Own, I)?.Losses == 5 && At(m.Own, R)?.Losses == 0 && At(m.Theirs, I)?.Losses == 6 && At(m.Theirs, R)?.Losses == 0, id + way + "three are moved to the archers on either side: nobody is lost by that (" + Told(At(m.Own, I)) + "; " + Told(At(m.Own, R)) + "; " + Told(At(m.Theirs, I)) + "; " + Told(At(m.Theirs, R)) + ")");
                Fell(its[10], mine); Fell(ours[10], his);
                m = Sees();
                _check(At(m.Own, I)?.Losses == 5 && At(m.Own, R)?.Losses == 1 && At(m.Theirs, I)?.Losses == 6 && At(m.Theirs, R)?.Losses == 1, id + way + "one of those falls: he counts for the formation he stood in last (" + Told(At(m.Own, I)) + "; " + Told(At(m.Own, R)) + "; " + Told(At(m.Theirs, I)) + "; " + Told(At(m.Theirs, R)) + ")");
            }

            /// <summary>A formation has died out, and another has its place in the army.</summary>
            private void LostInTheWave()
            {
                TheirsIn(true);
                Begins(Hold);
                Agent mine = _mine.ActiveAgents.First(a => a.Formation == F(I)), his = MenOf(_theirs.GetFormation(I)).First();
                foreach (Agent a in MenOf(_theirs.GetFormation(R)).ToList()) Fell(a, mine);
                foreach (Agent a in MenOf(F(R)).ToList()) Fell(a, his);
                Beats(20);
                Quietly(() => { for (int i = 0; i < 8; i++) { Man(_theirs, FormationClass.Ranged, 260 + i, 40).Formation = _theirs.GetFormation(R); Man(_mine, FormationClass.Ranged, i, 90).Formation = F(R); } });
                Beats(20);
                BattleMoment m = Sees();
                _check(At(m.Own, R)?.Men == 8 && At(m.Own, R).Losses == 0, "contract battle-new-men 3: its archers have died out and eight others have their place: that one begins at 0 (" + Told(At(m.Own, R)) + ")");
                _check(At(m.Theirs, R)?.Men == 8 && At(m.Theirs, R).Losses == 0, "contract battle-new-men 3: the same for mine, which it sees (" + Told(At(m.Theirs, R)) + ")");
                Fell(MenOf(F(R)).First(), his);
                m = Sees();
                _check(At(m.Theirs, R)?.Losses == 1, "contract battle-new-men 3: and counts on from there (" + Told(At(m.Theirs, R)) + ")");
            }

            /// <summary>New men come into its infantry; does the moment name a place where they arrive?</summary>
            private void WhereTheyCome()
            {
                foreach (var (what, behind, castle, holds, told) in new (string, bool, Action, bool, bool)[]
                {
                    ("the old way, in the open", false, null, false, true), ("the new way, in the open", true, null, false, false), ("the new way, it storms my castle", true, () => Castle(false), true, true), ("the new way, I storm its castle", true, () => Castle(true), false, false), ("the old way, I storm its castle", false, () => Castle(true), false, true)
                })
                {
                    TheirsIn(behind, castle, holds);
                    JObject first = Last;
                    if (what == "the new way, in the open") _check((string)first?["about"]?["new_men"] == "behind", "contract battle-new-men 1: its first message holds new_men: behind (" + Texts(first?["about"]?["new_men"]) + ")");
                    if (what == "the old way, in the open") _check(first?["about"] is JObject about && (about["new_men"] == null || about["new_men"].Type == JTokenType.Null), "contract battle-new-men 1: in the old way it is left out (" + Texts(first?["about"]?["new_men"]) + ")");
                    Begins(Hold);
                    Beats(10);
                    Quietly(() => { for (int i = 0; i < 6; i++) Man(_theirs, FormationClass.Infantry, 300 + i % 3, 70 + i / 3).Formation = _theirs.GetFormation(I); });
                    Beats(20);
                    int had = (int)Last["n"];
                    Agent mine = _mine.ActiveAgents.First(a => a.Formation == F(FormationClass.Cavalry));
                    foreach (Agent a in MenOf(_theirs.GetFormation(I)).Take(14).ToList()) Fell(a, mine);
                    JObject w = Next(had);
                    JToken at = w?["moment"]?["new_men_at"];
                    bool named = at is JArray, line = Texts(w?["changes"]).Contains("new men arrive at");
                    _check(w != null && named == told && line == told, "battle-talk.where-new-men: " + what + ": six new men have come into its infantry: " + (told ? "the next wake says where they arrive" : "the next wake names no place") + " (" + (w == null ? "no wake" : "place " + Texts(at) + "; " + Texts(w["changes"])) + "; it is the " + _theirs.Side + ")");
                }
            }

            /// <summary>What it reads in a wake: the losses of mine, and the line on what has changed.</summary>
            private void InItsWakes()
            {
                foreach (bool behind in new[] { true, false })
                {
                    TheirsIn(behind);
                    Begins(Hold);
                    int had = (int)Last["n"];
                    Agent mine = _mine.ActiveAgents.First(a => a.Formation == F(FormationClass.Cavalry)), his = MenOf(_theirs.GetFormation(R)).First();
                    Agent[] its = MenOf(_theirs.GetFormation(I)).ToArray(), ours = MenOf(F(I)).Where(a => a != _me).ToArray();
                    for (int i = 0; i < 8; i++) Fell(ours[i], his);
                    Quietly(() => { for (int i = 0; i < 5; i++) Man(_mine, FormationClass.Infantry, 5 + i, -10).Formation = F(I); });
                    for (int i = 0; i < 12; i++) Fell(its[i], mine);
                    JObject w = Next(had);
                    string way = behind ? "the new way: " : "the old way: ", changes = Texts(w?["changes"]);
                    JObject inf = (w?["moment"]?["theirs"] as JArray)?.OfType<JObject>().FirstOrDefault(f => (string)f["name"] == "their infantry");
                    _check((int?)inf?["losses"] == 8 && (int?)inf["men"] == 17, "battle-talk.their-losses: " + way + "eight of my infantry fell and five came: the wake it is sent has 17 men, eight lost (" + Texts(inf?["men"]) + ", " + Texts(inf?["losses"]) + "; " + (w == null ? "no wake" : Texts(w["why"])) + ")");
                    List<string> lines = (w?["changes"] as JArray ?? new JArray()).Select(x => (string)x).ToList();
                    if (behind) _check(lines.Count(l => l.StartsWith("their infantry") && l.Contains("men lost")) == 1 && lines.Contains("their infantry: 8 men lost, 5 joined (17 now)"), "contract battle-new-men 2: " + way + "and the line on what has changed reads as the contract has it (" + changes + ")");
                    else _check(!lines.Any(l => l.StartsWith("their infantry") && l.Contains("lost")), "contract battle-new-men 2: " + way + "the line on what has changed is as it was, without what it lost (" + changes + ")");
                    if (behind) _check(!lines.Any(l => l.Contains("new men arrive at")), "battle-talk.where-new-men: " + way + "and no line says where new men arrive (" + changes + ")");
                }
            }

            /// <summary>My lieutenant sees the same of either side.</summary>
            private void MineSees()
            {
                foreach (bool behind in new[] { true, false })
                {
                    string way = behind ? "the new way: " : "the old way: ";
                    _behind = behind;
                    NewMenMod.Says(behind);
                    try { Army(); } finally { _behind = false; }
                    Agent me = _me, his = MenOf(_theirs.GetFormation(R)).First();
                    Agent[] its = MenOf(_theirs.GetFormation(I)).ToArray(), ours = MenOf(F(I)).Where(a => a != _me).ToArray();
                    for (int i = 0; i < 6; i++) Dies(its[i], by: me);
                    for (int i = 0; i < 2; i++) Dies(ours[i], by: his);
                    Quietly(() => { _lieutenant.OnAgentFleeing(its[6]); its[6].Formation = null; });
                    OffTheField(its[6], _lieutenant);
                    Quietly(() => { for (int i = 0; i < 6; i++) Man(_theirs, FormationClass.Infantry, 205 + i, 10).Formation = _theirs.GetFormation(I); });
                    Frames(10);
                    BattleMoment m = _lieutenant.Moment(true);
                    _check(At(m.Theirs, I)?.Losses == 7 && At(m.Theirs, I).Men == 19 && At(m.Theirs, R)?.Losses == 0, "battle-lieutenant.sees-their-losses: " + way + "six of their infantry fell, one ran off the field, six others came: seven lost, though 19 stand there (" + Told(At(m.Theirs, I)) + "; " + Told(At(m.Theirs, R)) + ")");
                    Quietly(() => { for (int i = 0; i < 6; i++) Man(_mine, FormationClass.Infantry, -100 + i % 3, 70 + i / 3).Formation = F(I); });
                    Frames(20);
                    double[] at = _lieutenant.Moment(true).NewMenAt;
                    _check(at == null == behind, "battle-talk.where-new-men: " + way + "six new men have joined my infantry in the open: my lieutenant is told " + (behind ? "no place" : "where they arrive") + " (" + (at == null ? "none" : N0(at[0]) + "/" + N0(at[1])) + ")");
                    _check(At(m.Own, I)?.Losses == 2, "battle-written.lost-of-theirs: " + way + "two of my own infantry fell (" + Told(At(m.Own, I)) + ")");
                    BattleFormation t = At(m.Theirs, I);
                    _check(t?.Order == null && t?.Captain == null && t?.Morale == null && t?.Arrows == null, "battle-lieutenant.sees-theirs: " + way + "and still no order, captain, morale or arrows of theirs (" + t?.Order + ", " + t?.Captain + ", " + t?.Morale + ", " + t?.Arrows + ")");
                }
            }
        }
    }
}
