using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using BannerlordAgents;
using BannerlordAgents.Battle;
using Newtonsoft.Json.Linq;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using Path = System.IO.Path;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// Places that can't be used, and crossings as places, in the battle itself (contract battle-loading, "Where nobody is set down"; contract battle-crossings, section 4): what the enemy's agent is told when nobody is set
        /// down, what becomes of each place it names all the same, and how it and my lieutenant send men to a crossing. Written from the entries and the contracts alone; each check begins with the id of the entry it tests,
        /// or with "contract".
        /// </summary>
        private static void BattlePlacingBenchTests(string root)
        {
            CultureInfo was = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("de-DE");   // a computer that writes its numbers with a comma
                var files = new BattleCrossingsBench(Path.Combine(root, "crossings-" + DateTime.Now.ToString("HHmmssfff", CultureInfo.InvariantCulture)));
                foreach (Action part in new Action[] { files.Whole, files.Odd, files.TakenOnce, files.Marked, files.MarkedWithSpots })
                    try { part(); }
                    catch (Exception e) { Check(false, "contract battle-crossings 4: " + part.Method.Name + " ran to its end without an exception (" + e.GetType().Name + ": " + e.Message + " " + (e.StackTrace ?? "").Split('\n')[0].Trim() + ")"); }
            }
            finally { CultureInfo.CurrentCulture = was; }
            AppDomain own = AppDomain.CreateDomain("places and crossings", null, AppDomain.CurrentDomain.SetupInformation);
            try
            {
                var bench = (MyFormationsUnit)own.CreateInstanceAndUnwrap(typeof(MyFormationsUnit).Assembly.FullName, typeof(MyFormationsUnit).FullName);
                foreach (string line in bench.RunPlacing(Path.Combine(root, "their-placing", DateTime.Now.ToString("HHmmssfff", CultureInfo.InvariantCulture)))) Check(line[0] == '+', line.Substring(1));
            }
            finally { AppDomain.Unload(own); }
        }

        /// <summary>The file on the crossings, as the battle room writes it, and the marks that come of it. No game is needed for that.</summary>
        private sealed class BattleCrossingsBench
        {
            private readonly string _dir;
            public BattleCrossingsBench(string dir) { _dir = dir; }

            private const string Two = @"{""crossings"": [
                {""name"": ""crossing 1"", ""near"": [512.4, 300.0, 2.9], ""far"": [512.9, 330.1, 3.4], ""middle"": [512.6, 315.1, 3.2], ""ahead"": [0.02, 1.0], ""width"": 9.2, ""lines"": [""30 m long, 9 m wide at its narrowest"", ""6 men abreast in a line, 12 in a shield wall""]},
                {""name"": ""crossing 2"", ""near"": [600.0, 310.5, 1.0], ""far"": [640.25, 330.1, 1.5], ""middle"": [620.0, 320.0, 1.2], ""ahead"": [0.9, 0.44], ""width"": 31.0, ""lines"": [""45 m long, 31 m wide at its narrowest"", ""20 men abreast in a line, 40 in a shield wall""]}]}";

            private static bool Is(double[] a, params double[] b) => a != null && a.Length >= b.Length && Enumerable.Range(0, b.Length).All(i => Math.Abs(a[i] - b[i]) < 0.001);
            private static string Say(List<BattleCrossing> l) => l == null ? "null" : l.Count == 0 ? "none" : string.Join("; ", l.Select(c => c.Name + " " + (c.Near == null ? "?" : string.Join(" ", c.Near.Select(x => x.ToString(CultureInfo.InvariantCulture)))) + " " + c.Width?.ToString(CultureInfo.InvariantCulture)));

            public void Whole()
            {
                List<BattleCrossing> l = BattleCrossings.Read(Two);
                Check(l != null && l.Count == 2 && l[0].Name == "crossing 1" && l[1].Name == "crossing 2", "contract battle-crossings 4: both crossings of the file are read, in their order (" + Say(l) + ")");
                if (l == null || l.Count != 2) return;
                BattleCrossing c = l[0];
                Check(Is(c.Near, 512.4, 300.0, 2.9) && Is(c.Far, 512.9, 330.1, 3.4) && Is(c.Middle, 512.6, 315.1, 3.2) && Is(c.Ahead, 0.02, 1.0), "contract battle-crossings 4: its ends and its middle with their heights, and the way from near to far (" + Say(l) + ")");
                Check(c.Width == 9.2 && c.Lines != null && c.Lines.SequenceEqual(new[] { "30 m long, 9 m wide at its narrowest", "6 men abreast in a line, 12 in a shield wall" }), "contract battle-crossings 4: its width and its two lines (" + c.Width + "; " + (c.Lines == null ? "null" : string.Join(" / ", c.Lines)) + ")");
                l = BattleCrossings.Read("{\"crossings\": []}");
                Check(l != null && l.Count == 0, "contract battle-crossings 4: a field without one gives an empty list (" + Say(l) + ")");
                Check(BattleCrossings.NearEnd == ", near end" && BattleCrossings.FarEnd == ", far end", "contract battle-crossings 4: the two ends' names");
            }

            /// <summary>What can't be read is left out, the rest stays, and nothing is ever thrown.</summary>
            public void Odd()
            {
                const string good = "{\"name\": \"crossing 2\", \"near\": [1, 2, 3], \"far\": [4, 5, 6], \"middle\": [2, 3, 4], \"ahead\": [1, 0], \"width\": 8, \"lines\": []}";
                foreach (var (what, text) in new[] { ("nothing at all", (string)null), ("an empty file", ""), ("half a file", "{\"crossings\": [{\"name\": \"cross"), ("something else", "hello"), ("a number", "5"), ("an empty object", "{}"), ("no list", "{\"crossings\": 7}"), ("null in its place", "{\"crossings\": null}"), ("a bare list", "[]") })
                {
                    string got;
                    bool ok = false;
                    try { List<BattleCrossing> l = BattleCrossings.Read(text); ok = l == null || l.Count == 0; got = Say(l); } catch (Exception e) { got = "it threw " + e.GetType().Name; }
                    Check(ok, "contract battle-crossings 4: " + what + " gives no crossing, and nothing is thrown (" + got + ")");
                }
                foreach (var (what, bad) in new[]
                {
                    ("one without a name", "{\"near\": [1, 2, 3], \"far\": [4, 5, 6], \"middle\": [2, 3, 4], \"ahead\": [1, 0], \"width\": 8}"), ("one without its ends", "{\"name\": \"crossing 1\", \"width\": 8}"),
                    ("one whose end is a word", "{\"name\": \"crossing 1\", \"near\": \"here\", \"far\": [4, 5, 6], \"middle\": [2, 3, 4], \"ahead\": [1, 0]}"), ("one whose end has one number", "{\"name\": \"crossing 1\", \"near\": [1], \"far\": [4, 5, 6], \"middle\": [2, 3, 4], \"ahead\": [1, 0]}"),
                    ("a word", "\"crossing 1\""), ("null", "null"), ("a list", "[1, 2]")
                })
                {
                    string got;
                    bool ok = false;
                    try { List<BattleCrossing> l = BattleCrossings.Read("{\"crossings\": [" + bad + ", " + good + "]}"); ok = l != null && l.Count == 1 && l[0].Name == "crossing 2" && Is(l[0].Far, 4, 5, 6); got = Say(l); } catch (Exception e) { got = "it threw " + e.GetType().Name; }
                    Check(ok, "contract battle-crossings 4: " + what + " in the list is left out, and the other one is read (" + got + ")");
                }
                List<BattleCrossing> bare = BattleCrossings.Read("{\"crossings\": [{\"name\": \"crossing 1\", \"near\": [1, 2, 3], \"far\": [4, 5, 6], \"middle\": [2, 3, 4], \"ahead\": [1, 0], \"width\": null, \"more\": {\"x\": 1}}]}");
                Check(bare != null && bare.Count == 1 && bare[0].Width == null, "contract battle-crossings 4: without a width it is still a crossing, and what nobody knows is passed over (" + Say(bare) + ")");
            }

            public void TakenOnce()
            {
                string folder = Path.Combine(_dir, "20261226-204600");
                Directory.CreateDirectory(folder);
                var c = new BattleChannel("20261226-204600", "", 15, _dir, "");
                List<BattleCrossing> l = null;
                bool Comes(int ms) { for (int i = 0; i < ms / 20; i++) { if (c.Take(out l)) return true; Thread.Sleep(20); } return false; }
                Check(!Comes(600), "contract battle-crossings 4: as long as the file isn't there nothing is taken");
                File.WriteAllText(Path.Combine(folder, "crossings.json.tmp"), Two);
                File.Move(Path.Combine(folder, "crossings.json.tmp"), Path.Combine(folder, "crossings.json"));
                bool came = Comes(4000);
                Check(came && l != null && l.Count == 2 && l[1].Name == "crossing 2", "contract battle-crossings 4: as soon as it is there the crossings are taken (" + came + ", " + Say(l) + ")");
                Check(!Comes(1500), "contract battle-crossings 4: and once");
                c.Close();
            }

            // ---------- the marks ----------

            private static MyMark Mark(string name, double x, double y, double? width = null) => new MyMark { Name = name, At = new[] { x, y, 3 }, Face = new[] { 0.0, 1 }, Width = width, Lines = new List<string> { "30 m long, 9 m wide at its narrowest", "6 men abreast in a line, 12 in a shield wall" } };
            private static MyMark[] Three(int n) => new[] { Mark("crossing " + n, 500 + 50 * n, 315, 9.2), Mark("crossing " + n + BattleCrossings.NearEnd, 500 + 50 * n, 300), Mark("crossing " + n + BattleCrossings.FarEnd, 500 + 50 * n, 330) };
            private static string Shown(BattleMarkBook b) => b.Shown.Count == 0 ? "nothing" : string.Join("; ", b.Shown.Select(m => m.Name));
            private static string Back(List<string> l) => l == null ? "null" : l.Count == 0 ? "nothing" : string.Join("; ", l.Select(x => x ?? "null"));
            private static bool Are(BattleMarkBook b, params string[] names) => b.Shown.Select(m => m.Name).OrderBy(x => x, StringComparer.Ordinal).SequenceEqual(names.OrderBy(x => x, StringComparer.Ordinal));

            public void Marked()
            {
                var b = new BattleMarkBook();
                b.Keep(Three(1).Concat(Three(2)));
                Check(b.Shown.Count == 0, "contract battle-crossings 4: the crossings are known, and none is marked until it is named (" + Shown(b) + ")");
                Check(b.By("crossing 1")?.Width == 9.2 && Math.Abs((b.By("crossing 2, far end")?.At?[1] ?? 0) - 330) < 0.01 && b.By("crossing 1, near end")?.Width == null, "battle-lieutenant.crossing-marked: each crossing and each of its ends is known by its name");
                int v = b.Version;
                List<string> no = b.Show(new List<string> { "crossing 1", " Crossing 2, far end " });
                Check(Are(b, "crossing 1", "crossing 2, far end") && no != null && no.Count == 0 && b.Version != v, "battle-lieutenant.crossing-marked: a crossing and the far end of another are marked by their names (" + Shown(b) + "; given back: " + Back(no) + ")");
                Check(b.By("crossing 1")?.Lines != null && b.Shown.First(m => m.Name == "crossing 1").Lines.Contains("6 men abreast in a line, 12 in a shield wall"), "contract battle-crossings 4: with its two lines beside it");
                // one name is known and one isn't
                no = b.Show(new List<string> { "crossing 7", "crossing 2" });
                Check(Are(b, "crossing 2") && no != null && no.SequenceEqual(new[] { "crossing 7" }), "battle-lieutenant.crossing-marked: the one that is known is marked, the other name comes back (" + Shown(b) + "; given back: " + Back(no) + ")");
                // none is known: what stands stays
                v = b.Version;
                no = b.Show(new List<string> { "crossing 7", "the old bridge" });
                Check(Are(b, "crossing 2") && no != null && no.SequenceEqual(new[] { "crossing 7", "the old bridge" }) && b.Version == v, "battle-lieutenant.crossing-marked: when none is known the marks that stand stay, and both names come back (" + Shown(b) + "; given back: " + Back(no) + ")");
                no = b.Show(new List<string>());
                Check(b.Shown.Count == 0 && (no == null || no.Count == 0), "contract battle-crossings 4: an empty list takes all marks away, as before (" + Shown(b) + ")");
                no = b.Show(new List<string> { "crossing 7" });
                Check(b.Shown.Count == 0 && no != null && no.SequenceEqual(new[] { "crossing 7" }), "battle-lieutenant.crossing-marked: with nothing marked an unknown name marks nothing (" + Shown(b) + ")");
                b.Show(new List<string> { "crossing 1" });
                b.Clear();
                Check(b.Shown.Count == 0 && b.By("crossing 1") != null && b.Show(new List<string> { "crossing 1" })?.Count == 0 && Are(b, "crossing 1"), "contract, marks: cleared it is still known, and can be marked again (" + Shown(b) + ")");
                // no crossings in this field
                b = new BattleMarkBook();
                b.Keep(new MyMark[0]); b.Keep(null);
                Check(b.Show(new List<string> { "crossing 1" })?.SequenceEqual(new[] { "crossing 1" }) == true, "contract battle-crossings 4: where there are none the name comes back, and nothing is thrown");
            }

            public void MarkedWithSpots()
            {
                var b = new BattleMarkBook();
                b.Looked(SpotQuestion.Read(new JObject
                {
                    ["id"] = "a1", ["what"] = "spots", ["for"] = "archers", ["men"] = 80, ["find"] = null, ["keep"] = true, ["see"] = new JArray(new JObject { ["name"] = "their infantry" }),
                    ["try"] = new JArray(Enumerable.Range(0, 6).Select(i => new JObject { ["at"] = new JArray(100 + 30 * i, 200, 5), ["face"] = new JArray(0, 1), ["width"] = 46, ["room"] = 72, ["stands"] = new JArray(new JArray(100 + 30 * i, 200, 5)) }))
                }), Enumerable.Range(1, 6).Select(i => new SpotRow { Name = "spot " + i, At = new[] { 70 + 30.0 * i, 200, 5 }, Way = 140, See = new List<SpotSeen> { new SpotSeen { Lines = 48, Free = 41, InRange = 37, Near = 72, Far = 118, Above = 14 } }, Hidden = new List<SpotSeen>(), Front = new List<double[]>() }).ToList());
                b.Keep(Enumerable.Range(1, 5).SelectMany(n => Three(n)));
                List<string> no = b.Show(new List<string> { "spot 2", "crossing 3", "spot 9" });
                Check(Are(b, "spot 2", "crossing 3") && no != null && no.SequenceEqual(new[] { "spot 9" }), "battle-lieutenant.crossing-marked: spots and crossings are marked side by side (" + Shown(b) + "; given back: " + Back(no) + ")");
                b.Show(Enumerable.Range(1, 6).Select(i => "spot " + i).Concat(Enumerable.Range(1, 5).Select(i => "crossing " + i)).ToList());
                Check(b.Shown.Count == BattleMarkBook.SpotsMost, "battle-lieutenant.spots-most: no more than " + BattleMarkBook.SpotsMost + " of both together (" + Shown(b) + ")");
                b.ShowFound("k1", false);
                Check(b.Shown.All(m => m.No == null), "contract, marks: and a crossing is never a refused place (" + Shown(b) + ")");
            }
        }
    }

    internal sealed partial class MyFormationsUnit
    {
        public string[] RunPlacing(string dir)
        {
            InstalledGame.Find();
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            GoPlacing(dir);
            return _lines.ToArray();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void GoPlacing(string dir)
        {
            try { new Field(Check, dir).RunPlacing(); }
            catch (Exception e) { Check(false, "contract: places and crossings could be tried on the game's own types (" + (e.InnerException ?? e).ToString().Replace("\r\n", " | ") + ")"); }
        }

        private sealed partial class Field
        {
            private const string Stands1 = "the field is loaded and both armies stand on it; nobody is set down in this battle, and ", Answered1 = "the fight begins once you have answered", Nothing1 = "nothing waits for your answer",
                                 Nobody1 = "nobody is set down in this battle", Begun1 = "the fight had begun";
            private bool _placesNobody;   // the loading waits for its answer, and I place nobody: the game's placing phase is over as the armies stand there

            public void RunPlacing()
            {
                TheirsReady();
                RetreatReady();
                foreach (Action part in new Action[] { ToldThatNobodyIs, ToldNothingWhereMenAre, EachPlaceNamed, NoMarchWhenOff, TooLateForPlaces, ToACrossing, MyLieutenantToACrossing, TheFieldForHisRoom, WhatHasChanged })
                    try { _kindSaid = null; part(); }
                    catch (Exception e) { _check(false, "contract: " + part.Method.Name + " ran to its end without an exception (" + (e.InnerException ?? e).ToString().Replace("\r\n", " | ") + ")"); }
                    finally { _kindSaid = null; _least = null; _placesNobody = false; _moreOptions = new string[0]; _roomThere = false; RetreatKeys.Down.Clear(); }
            }

            /// <summary>A battle with the enemy's agent. waits: the loading waits for its plan; nobody: I place nobody; more: lines of battle.txt.</summary>
            private bool Loads(bool waits, bool nobody, params string[] more)
            {
                _least = waits ? 0 : nobody ? (int?)null : 31;   // its army has 30 men
                _placesNobody = nobody;
                _moreOptions = more;
                _opens = () => StateOfTheGame(waits && nobody);
                try { Theirs(); } finally { _opens = null; _least = null; _placesNobody = false; _moreOptions = new string[0]; }
                return Until(() => Last != null && (string)Last["asks"] == "plan", Long);
            }
            /// <summary>Where I place nobody the battle's own time has to stand still while the loading waits. The game's state of the battle does that, with its screen; nothing else here needs either.</summary>
            private void StateOfTheGame(bool there) => Quietly(() =>
            {
                MissionState state = null;
                if (there)
                {
                    state = Bare<MissionState>();
                    Set(state, "CurrentMission", _m);
                    Type screen = Assembly.Load("TaleWorlds.MountAndBlade.View").GetType("TaleWorlds.MountAndBlade.View.Screens.MissionScreen", true);
                    state.Handler = (TaleWorlds.MountAndBlade.Source.Missions.Handlers.IMissionSystemHandler)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(screen);
                }
                typeof(MissionState).GetProperty("Current", BindingFlags.Static | BindingFlags.Public).GetSetMethod(true).Invoke(null, new object[] { state });
            });
            private const string Unplaced = "battle_wait_unplaced = on";   // as it ships; the settings begin without it
            private static bool? SetsDown(JObject w) => w?["sets_down"] == null || w["sets_down"].Type == JTokenType.Null ? (bool?)null : (bool)w["sets_down"];
            private static bool Left(JObject w) => w != null && w["sets_down"] == null;

            private void ToldThatNobodyIs()
            {
                foreach (var (what, waits, nobody, more) in new (string, bool, bool, string[])[]
                {
                    ("I place nobody, and nothing waits", false, true, new string[0]), ("I place nobody, and the loading waits for its plan", true, true, new[] { Unplaced }),
                    ("I place my men, and nothing waits for its plan", false, false, new string[0]), ("I place my men, the loading waits, and placing is switched off", true, false, new[] { "battle_place = off" })
                })
                {
                    if (!Loads(waits, nobody, more)) { _check(false, "battle-placing.none-told: " + what + ": it is asked for its plan at all"); continue; }
                    JObject w = Last;
                    bool holds = _agent.HoldsPicture(out string say);
                    _check(holds == waits, "contract battle-loading: the scene is as it should be: " + what + " (" + (holds ? "it waits" : "nothing waits") + ", " + say + ")");
                    _check(SetsDown(w) == false, "battle-placing.none-told: " + what + ": the message that shows it the field says that nobody is set down (sets_down " + (w["sets_down"] ?? "left out") + ")");
                    string[] why = (w["why"] as JArray)?.Select(x => (string)x).ToArray() ?? new string[0];
                    _check(why.Contains(Stands1 + (waits ? Answered1 : Nothing1)), "contract battle-loading: and why it is woken, word for word, " + what + " (" + Texts(w["why"]) + ")");
                }
                // as the battle opens, and in the fight, nothing of it is said
                _check(Wakes().Where(x => (string)x["kind"] != "field").All(Left), "contract battle-loading: only the message of the kind `field` has it");
                int n = (int)Last["n"];
                Answers("{'wake': " + n + ", 'orders': []}");
                JObject next = Next(n, Long);
                _check(next == null || Left(next), "contract battle-loading: and no later one (" + next?["kind"] + ", " + next?["sets_down"] + ")");
            }

            private void ToldNothingWhereMenAre()
            {
                if (!Loads(true, false)) { _check(false, "battle-placing.none-told: it is asked for its plan at all"); return; }
                JObject w = Last;
                _check(_agent.HoldsPicture(out string say) && Left(w) && !Texts(w["why"]).Contains(Nobody1), "contract battle-loading: I place my men and the loading waits for its plan: its men can be set down, and the message is as it always was (" + say + "; sets_down " + (w["sets_down"] ?? "left out") + "; " + Texts(w["why"]) + ")");
            }

            /// <summary>Its own metres on the map.</summary>
            private Vec2 OnMap(double ahead, double beside)
            {
                JToken f = Wakes().Select(w => w["frame"]).Last(x => x is JObject);
                double x = (double)f["x"], y = (double)f["y"], ax = (double)f["ax"], ay = (double)f["ay"];
                return new Vec2((float)(x + ahead * ax + beside * ay), (float)(y + ahead * ay - beside * ax));
            }
            private float Off2(Formation f, Vec2 to) => f.OrderPosition.Distance(to);
            private string[] Lasts(JObject w) => (w?["last"] as JArray)?.Select(x => (string)x).ToArray() ?? new string[0];

            /// <summary>It names two places all the same, one with an order for the same men.</summary>
            private void EachPlaceNamed()
            {
                foreach (bool waits in new[] { false, true })
                {
                    string when = waits ? "I place nobody, and the loading waited" : "I place nobody";
                    if (!Loads(waits, true, waits ? new[] { Unplaced } : new string[0])) { _check(false, "battle-placing.unused-told: it is asked for its plan at all"); continue; }
                    int n = (int)Last["n"];
                    Answers("{'wake': " + n + ", 'place': [{'formation': 'infantry', 'at': [30.5, -12]}, {'formation': 'archers', 'at': [-40, 300]}], 'orders': [{'formation': 'archers', 'do': 'stop', 'why': 'hold'}]}");
                    if (waits) Quietly(() => Set(_agent, "_hold", false));
                    JObject w = Next(n, Long);
                    Formation inf = _theirs.GetFormation(I), arc = _theirs.GetFormation(R);
                    bool goes = Until(() => Does(inf) == "Move", Long);
                    string[] last = Lasts(w);
                    _check(last.Count(l => new[] { "[30, -12]", "[31, -12]" }.Any(at => l == "infantry: not set down at " + at + ", " + Nobody1 + "; it marches there instead")) == 1, "battle-placing.unused-told: " + when + ": a place it named becomes a march, and its next message says so word for word (" + All0(last) + ")");
                    _check(goes && Off2(inf, OnMap(30.5, -12)) < 8, "battle-placing.unused-told: and they march there (" + Does(inf) + ", " + N0(Off2(inf, OnMap(30.5, -12))) + " m from it)");
                    _check(last.Count(l => l == "archers: not set down at [-40, 300], " + Nobody1 + "; its order counts") == 1, "battle-placing.order-first: " + when + ": with an order for the same men in the answer the place falls away, and it is told so (" + All0(last) + ")");
                    _check(Does(arc) != "Move" || Off2(arc, OnMap(-40, 300)) > 50, "battle-placing.order-first: and the archers do as they were ordered (" + Does(arc) + ", " + N0(Off2(arc, OnMap(-40, 300))) + " m from the place)");
                    if (w == null) continue;
                    n = (int)w["n"];
                    Answers("{'wake': " + n + ", 'orders': []}");
                    Waits1(700);
                    _check(Wakes().Count(x => Texts(x["last"]).Contains("not set down")) == 1, "contract battle-loading: once, with the next message and no later one (" + Wakes().Count(x => Texts(x["last"]).Contains("not set down")) + ")");
                }
            }

            private void NoMarchWhenOff()
            {
                foreach (bool waits in new[] { false, true })
                {
                    if (!Loads(waits, !waits, "battle_place = off")) { _check(false, "battle-placing.unused-told: it is asked for its plan at all"); continue; }
                    int n = (int)Last["n"];
                    Vec2 stood = _theirs.GetFormation(I).OrderPosition;
                    Answers("{'wake': " + n + ", 'place': [{'formation': 'infantry', 'at': [30, 0]}, {'formation': 'archers', 'at': [60, -25]}], 'orders': [{'formation': 'archers', 'do': 'go', 'at': [5, 40], 'why': 'there'}]}");
                    if (waits) Quietly(() => { Set(_agent, "_hold", false); Set(_m, "_missionMode", MissionMode.Battle); Set(_m, "IsDeploymentFinished", true); });
                    JObject w = Next(n, Long);
                    Formation inf = _theirs.GetFormation(I), arc = _theirs.GetFormation(R);
                    bool goes = Until(() => Does(arc) == "Move", Long);
                    Waits1(300);
                    string[] last = Lasts(w);
                    _check(last.Contains("infantry: not set down at [30, 0], placing is switched off") && last.Contains("archers: not set down at [60, -25], placing is switched off") && !last.Any(l => l.Contains("your places were left out")), "battle-placing.unused-told: placing is switched off: each place is named with that as its reason (" + All0(last) + ")");
                    _check(Off2(inf, OnMap(30, 0)) > 15 || Does(inf) != "Move", "contract battle-loading: and there nobody marches instead (" + Does(inf) + ", " + N0(Off2(inf, OnMap(30, 0))) + " m from it; before " + stood + ")");
                    _check(goes && Off2(arc, OnMap(5, 40)) < 8, "contract battle-loading: the archers' order is given as always (" + Does(arc) + ", " + N0(Off2(arc, OnMap(5, 40))) + " m from where it goes)");
                }
            }

            /// <summary>Its men could have been set down; but I have begun the fight before its answer came.</summary>
            private void TooLateForPlaces()
            {
                if (!Loads(true, false)) { _check(false, "battle-placing.no-jumping: it is asked for its plan at all"); return; }
                int n = (int)Last["n"];
                Quietly(() => { Set(_agent, "_hold", false); Set(_m, "_missionMode", MissionMode.Battle); Set(_m, "IsDeploymentFinished", true); });
                Waits1(300);
                string to = Path.Combine(_files, "answer-" + n.ToString("000", CultureInfo.InvariantCulture) + ".json");
                File.WriteAllText(to + ".tmp", ("{'n': " + n + ", 'ok': true, 'seconds': 2.0, 'answer': {'wake': " + n + ", 'place': [{'formation': 'infantry', 'at': [30, 0]}, {'formation': 'archers', 'at': [-40, 300]}], 'orders': [{'formation': 'archers', 'do': 'stop', 'why': 'hold'}]}}").Replace('\'', '"'));
                File.Move(to + ".tmp", to);
                Until(() => Does(_theirs.GetFormation(I)) == "Move", Long);
                if (!Wakes().Any(w => Texts(w["last"]).Contains("not set down")))
                {
                    int m = (int)Last["n"];
                    if (m > n) Answers("{'wake': " + m + ", 'orders': []}");
                    Agent me = _mine.ActiveAgents.First();   // something has to wake it again
                    foreach (Agent a in MenOf(_theirs.GetFormation(I)).Take(12).ToArray()) Fell(a, me);
                    Until(() => Wakes().Any(w => Texts(w["last"]).Contains("not set down")), Long);
                }
                string[] last = Wakes().SelectMany(Lasts).Where(l => l.Contains("not set down")).ToArray();
                _check(last.Contains("infantry: not set down at [30, 0], " + Begun1 + "; it marches there instead") && last.Contains("archers: not set down at [-40, 300], " + Begun1 + "; its order counts") && last.Length == 2, "battle-placing.unused-told: the answer came after the fight had begun: each place is named with that as its reason (" + All0(last) + ")");
                _check(Does(_theirs.GetFormation(I)) == "Move" && Off2(_theirs.GetFormation(I), OnMap(30, 0)) < 8, "battle-placing.no-jumping: nobody jumps there, the infantry marches (" + Does(_theirs.GetFormation(I)) + ")");
            }

            // ---------- a crossing as a place ----------

            private static readonly Vec2 Near2 = new Vec2(150, 20), Mid2 = new Vec2(130, 20), Far2 = new Vec2(110, 20);
            private const string OneCrossing = "{\"crossings\": [{\"name\": \"crossing 1\", \"near\": [150, 20, 5], \"far\": [110, 20, 5], \"middle\": [130, 20, 5], \"ahead\": [-1, 0], \"width\": 9.25, \"lines\": [\"40 m long, 9 m wide at its narrowest\", \"6 men abreast in a line, 12 in a shield wall\"]}]}";
            private static void HandOver(string folder) { File.WriteAllText(Path.Combine(folder, "crossings.json.tmp"), OneCrossing); File.Move(Path.Combine(folder, "crossings.json.tmp"), Path.Combine(folder, "crossings.json")); }
            /// <summary>Which way the men were told to look, and how wide to stand.</summary>
            private static Vec2 LooksTo(Formation f) { object o = f.FacingOrder; FieldInfo at = o.GetType().GetFields(All).FirstOrDefault(x => !x.IsStatic && x.FieldType == typeof(Vec2)); return at == null ? Vec2.Zero : (Vec2)at.GetValue(o); }
            private static float Flank(Formation f)
            {
                object o = f.FormOrder;
                PropertyInfo p = o.GetType().GetProperty("CustomFlankWidth", All);
                FieldInfo v = o.GetType().GetFields(All).FirstOrDefault(x => !x.IsStatic && x.FieldType == typeof(float));
                return p != null ? Convert.ToSingle(p.GetValue(o), CultureInfo.InvariantCulture) : v != null ? (float)v.GetValue(o) : float.NaN;
            }
            private string AtCrossing(Formation f) => Does(f) + " to " + f.OrderPosition + ", looking " + LooksTo(f) + ", " + f.FormOrder.OrderEnum + " " + Flank(f).ToString("0.0", CultureInfo.InvariantCulture) + " m";
            private static bool Nearest(Formation f, Vec2 to) => f.OrderPosition.Distance(to) < 9 && new[] { Near2, Mid2, Far2 }.All(p => f.OrderPosition.Distance(to) <= f.OrderPosition.Distance(p) + 0.01f);

            private void ToACrossing()
            {
                foreach (var (name, to) in new[] { ("crossing 1", Mid2), ("crossing 1, near end", Near2), ("Crossing 1, far end", Far2) })
                {
                    Theirs();
                    Until(() => Last != null, Long);
                    HandOver(_files);
                    int n = (int)Last["n"];
                    Answers("{'wake': " + n + ", 'orders': [{'formation': 'infantry', 'do': 'go', 'at': '" + name + "', 'why': 'over there'}]}");
                    Formation inf = _theirs.GetFormation(I);
                    Until(() => Does(inf) == "Move", Long);
                    Waits1(200);
                    _check(Does(inf) == "Move" && Nearest(inf, to), "battle-picture.crossing-place: the enemy's agent sends its infantry to \"" + name + "\": they march there (" + AtCrossing(inf) + "; " + Told1() + ")");
                    _check(LooksTo(inf).DotProduct(new Vec2(-1, 0)) > 0.9f, "contract battle-crossings 4: without a facing they look the way from the near end to the far one, at \"" + name + "\" (" + AtCrossing(inf) + ")");
                }
                // as wide as it is where the order says so, and a name that isn't there
                Theirs();
                Until(() => Last != null, Long);
                HandOver(_files);
                int k = (int)Last["n"];
                Answers("{'wake': " + k + ", 'orders': [{'formation': 'infantry', 'do': 'go', 'at': 'crossing 1', 'width': 'fit', 'why': 'over there'}, {'formation': 'archers', 'do': 'go', 'at': 'crossing 2', 'why': 'over there'}]}");
                Formation f = _theirs.GetFormation(I), other = _theirs.GetFormation(R);
                Until(() => Does(f) == "Move", Long);
                JObject w = Next(k, Long);
                _check(Nearest(f, Mid2) && Math.Abs(Flank(f) - 9.25f) < 1.6f, "contract battle-crossings 4: with \"width\": \"fit\" they stand as wide as it is at its narrowest, 9 m (" + AtCrossing(f) + ")");
                _check(Lasts(w).Any(l => l.StartsWith("archers", StringComparison.Ordinal) && l.Contains("not given") && l.Contains("\"crossing 2\"")) && new[] { Near2, Mid2, Far2 }.All(p => other.OrderPosition.Distance(p) > 9), "battle-picture.crossing-place: a crossing nobody named is refused, by that name, and nobody goes to another one instead (" + Texts(w?["last"]) + "; " + AtCrossing(other) + ")");
                // places it names at a crossing where nobody is set down
                Theirs();
                Until(() => Last != null, Long);
                HandOver(_files);
                k = (int)Last["n"];
                Answers("{'wake': " + k + ", 'place': [{'formation': 'infantry', 'at': 'crossing 1, near end'}]}");
                f = _theirs.GetFormation(I);
                Until(() => Does(f) == "Move", Long);
                w = Next(k, Long);
                _check(Lasts(w).Contains("infantry: not set down at crossing 1, near end, " + Nobody1 + "; it marches there instead") && Nearest(f, Near2), "contract battle-loading: the place stands in the line as the answer had it, a name too (" + All0(Lasts(w)) + "; " + AtCrossing(f) + ")");
            }

            /// <summary>My lieutenant is asked nothing while the battle loads. So the game writes the field down for his room as soon as both armies stand on it; not in a storm.</summary>
            private void TheFieldForHisRoom()
            {
                // the shapes of a wake, on this very field: it has neither a scene nor an edge, so neither stands there
                Theirs();
                Until(() => Wakes().Any(w => w["ground"] is JObject), Long);
                JObject like = Wakes().Select(w => w["ground"]).OfType<JObject>().LastOrDefault();
                string[] shape = like?.Properties().Select(p => p.Name).ToArray() ?? new string[0];
                foreach (string what in new[] { "in the open", "before the fight, while I place my men", "in a storm" })
                {
                    _roomThere = true;
                    if (what == "in a storm") Siege(true); else Army(what == "in the open");
                    string file = Path.Combine(_lieutenantFolder, "field.json");
                    var since = System.Diagnostics.Stopwatch.StartNew();
                    while (!File.Exists(file) && since.ElapsedMilliseconds < (what == "in a storm" ? 1500 : 5000)) { Alive(); Frames(1); Thread.Sleep(5); }
                    JObject f = File.Exists(file) ? JObject.Parse(Whole(file)) : null;
                    if (what == "in a storm") { _check(f == null, "contract battle-crossings 2: " + what + ": no field.json is written (" + (f == null ? "none" : f.ToString(Newtonsoft.Json.Formatting.None).Substring(0, 120)) + ")"); continue; }
                    JToken x = f?["frame"]?["x"], ax = f?["frame"]?["ax"];
                    _check(x != null && ax != null && f["ground"] is JObject g && shape.Length > 0 && shape.All(k => g[k] != null) && g.Properties().All(p => shape.Contains(p.Name)), "contract battle-crossings 2: " + what + ": both armies stand there, and field.json has the frame and the ground, in the shapes of a wake (" + (f == null ? "not there" : string.Join(", ", f.Properties().Select(p => p.Name)) + "; ground: " + string.Join(", ", (f["ground"] as JObject)?.Properties().Select(p => p.Name) ?? new string[0])) + "; a wake's: " + string.Join(", ", shape) + ")");
                }
            }

            /// <summary>The whole way, from my words to the file the battle room reads: what has changed on the game's own field since the last message it answered, and nothing of an enemy who was hidden from me.</summary>
            private void WhatHasChanged()
            {
                foreach (bool hides in new[] { false, true })
                {
                    string where = hides ? "I attack and place my men first" : "the fight is on";
                    _roomThere = true;
                    Army(!hides);
                    if (hides) AskPlacing();
                    var talk = new LieutenantBattleTalk(_lieutenant, "The war stands well.");
                    talk.Open();
                    JObject Words(string words, int ms = 6000)
                    {
                        int had = Files1().Count;
                        talk.Says(words);
                        var since = System.Diagnostics.Stopwatch.StartNew();
                        while (Files1().Count == had && since.ElapsedMilliseconds < ms) { Alive(); Frames(1); talk.Tick(0.02); Thread.Sleep(5); }
                        return Files1().LastOrDefault();
                    }
                    void Reads(JObject wake)
                    {
                        string to = Path.Combine(_lieutenantFolder, "answer-" + ((int)wake["n"]).ToString("000", CultureInfo.InvariantCulture) + ".json");
                        File.WriteAllText(to + ".tmp", "{\"n\": " + wake["n"] + ", \"ok\": true, \"seconds\": 2.0, \"answer\": {\"say\": \"Good.\"}}");
                        File.Move(to + ".tmp", to);
                        for (int i = 0; i < 150; i++) { Alive(); Frames(1); talk.Tick(0.02); Thread.Sleep(5); }
                    }
                    JObject one = Words("How do they stand?");
                    if (one == null) { _check(false, "battle-lieutenant.told-changes: " + where + ": my words go out at all"); continue; }
                    bool hidden = ((one["moment"]?["theirs"] as JArray)?.Count ?? 0) == 0;
                    _check(Lines1(one).Length == 0 && hidden == hides, "contract, its battle room: " + where + ": the first words bring no changes (" + All0(Lines1(one)) + "; of theirs " + (hidden ? "nothing" : "all") + ")");
                    Reads(one);
                    if (hides) { Quietly(() => { Set(_m, "_missionMode", MissionMode.Battle); Set(_m, "IsDeploymentFinished", true); }); Frames(10); }
                    KillingBlow arrow = default(KillingBlow);
                    arrow.IsMissile = true; arrow.IsValid = true; arrow.WeaponClass = (int)WeaponClass.Arrow;
                    Agent foe = _theirs.ActiveAgents.First();
                    arrow.OwnerId = foe.Index;
                    foreach (Agent a in MenOf(F(I)).Take(7).ToArray()) Dies(a, arrow, by: foe);
                    Frames(5);
                    JObject two = Words("And now?");
                    string[] got = Lines1(two);
                    _check(got.Any(l => l.Contains(N(I)) && l.Contains("7") && l.Contains("arrows")), "battle-lieutenant.told-changes: " + where + ": seven of my infantry have fallen to arrows since: it is told with my next words (" + All0(got) + ")");
                    _check((((two?["moment"]?["theirs"] as JArray)?.Count ?? 0) > 0) && !got.Any(l => l.Contains("their ")), (hides ? "battle-lieutenant.hidden-not-new: " : "battle-lieutenant.told-changes: ") + where + ": of theirs, who stand as they stood, nothing is said (" + All0(got) + ")");
                    // those words get no answer: the next ones tell it once more
                    JObject three = Words("Well?");
                    _check(Lines1(three).Any(l => l.Contains(N(I)) && l.Contains("7")), "battle-lieutenant.told-changes: " + where + ": those words got no answer: the next ones tell the same (" + All0(Lines1(three)) + ")");
                    Reads(three ?? two);
                    JObject four = Words("Good");
                    _check(four != null && !Lines1(four).Any(l => l.Contains("7 ")), "battle-lieutenant.told-changes: " + where + ": and once answered it isn't told again (" + All0(Lines1(four)) + ")");
                    talk.Close();
                }
            }
            private List<JObject> Files1() => Directory.GetFiles(_lieutenantFolder, "wake-*.json").OrderBy(f => f, StringComparer.Ordinal).Select(f => JObject.Parse(Whole(f))).Where(w => (string)w["kind"] == "words").ToList();
            private static string[] Lines1(JObject wake) => (wake?["changes"] as JArray)?.Select(x => (string)x).ToArray() ?? new string[0];

            private void MyLieutenantToACrossing()
            {
                foreach (var (name, to) in new[] { ("crossing 1", Mid2), ("crossing 1, near end", Near2), ("crossing 1, far end", Far2) })
                {
                    _roomThere = true;
                    Army();
                    HandOver(_lieutenantFolder);
                    for (int i = 0; i < 100; i++) { Alive(); Frames(2); Thread.Sleep(5); }
                    MySideTaken t = Give(Orders(Order(R, "'do': 'go', 'at': '" + name + "'")));
                    Frames(10);
                    _check(t.Any && Does(F(R)) == "Move" && Nearest(F(R), to) && LooksTo(F(R)).DotProduct(new Vec2(-1, 0)) > 0.9f, "battle-picture.crossing-place: my lieutenant sends the archers to \"" + name + "\": they march there and look over it (" + AtCrossing(F(R)) + "; refused " + All0(t.Refused) + ")");
                    if (to != Mid2) continue;
                    List<string> no = _lieutenant.Mark(new List<string> { "crossing 1, far end", "crossing 4" }), marks = _lieutenant.Marks ?? new List<string>();
                    _check(no != null && no.SequenceEqual(new[] { "crossing 4" }) && marks.Count == 1 && marks[0].Contains("crossing 1, far end"), "battle-lieutenant.crossing-marked: one end of it can be marked on the field, and a name that isn't known comes back (" + All0(no ?? new List<string> { "null" }) + "; marked " + All0(marks) + ")");
                    no = _lieutenant.Mark(new List<string> { "crossing 4" }); marks = _lieutenant.Marks ?? new List<string>();
                    _check(no != null && no.SequenceEqual(new[] { "crossing 4" }) && marks.Count == 1, "battle-lieutenant.crossing-marked: when none is known the mark that stands stays (" + All0(marks) + ")");
                    no = _lieutenant.Mark(new List<string> { "crossing 1" }); marks = _lieutenant.Marks ?? new List<string>();
                    _check(marks.Count == 1 && marks[0].Contains("crossing 1") && !marks[0].Contains("far end") && marks[0].Contains("9 m wide at its narrowest"), "contract battle-crossings 4: the crossing itself is marked with its numbers (" + All0(marks) + ")");
                    no = _lieutenant.Mark(new List<string>()); marks = _lieutenant.Marks ?? new List<string>();
                    _check(marks.Count == 0, "battle-lieutenant.marks-go: an empty list takes it away (" + All0(marks) + ")");
                }
            }
        }
    }
}
