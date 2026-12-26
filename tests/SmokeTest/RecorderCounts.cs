using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using BannerlordAgents;
using Newtonsoft.Json.Linq;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// The unit recorder-counts (ontology/units.yaml): men still to come, and what each formation's men carry, ride and can do. Written from the unit's entries and its contract
        /// alone, without seeing the code; each check begins with the id of the entry it tests, or with "contract". The men and the clock are made up. The replay's half is
        /// tests/ontology/recorder_counts_test.py. Where the numbers come from in the game, the time a count takes there and that it rests in a snapshot's frame need a battle:
        /// they are for a reader and the first recording.
        /// </summary>
        private static void RecorderCountsTests(string root)
        {
            void Part(string what, Action test)
            {
                try { test(); }
                catch (Exception e) { Check(false, what + ": stopped by " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace?.Split('\n').FirstOrDefault()?.Trim()); }
            }

            // ---- when a count begins

            Part("recorder.counts-on", () =>
            {
                var f = new KitField(5);
                foreach (double t in new[] { 0, 0.5, 1.75 }) f.Tick(t);
                BattleCountRow none = f.Count.Take();
                f.Add(3);
                f.Tick(2);
                BattleCountRow got = f.Count.Take();
                Check(none == null && Short(got) == "from 2 to 2, 3 men", "recorder.counts-on: while nobody stands on the field no count begins; the first begins as soon as men do (" + Short(none) + "; then " + Short(got) + ")");
                Due(f, 6.75, "none", "just before 5 seconds are over no new count begins");
                Due(f, 7, "from 7 to 7, 3 men", "exactly 5 seconds after the beginning of the one before it does");
                Due(f, 11.75, "none", "the next one waits again");
                Due(f, 12.25, "from 12.25 to 12.25, 3 men", "it begins in the first frame after it was due");
                Due(f, 17, "none", "5 seconds run from when the one before really began, not from when it was due");
                Due(f, 17.25, "from 17.25 to 17.25, 3 men", "and then it begins");
                Due(f, 40.5, "from 40.5 to 40.5, 3 men", "after a long pause one count begins");
                Due(f, 40.75, "none", "and those missed are not made up for");
                Due(f, 45.5, "from 45.5 to 45.5, 3 men", "the next is due 5 seconds after it");
                Check(f.Asked == 3 + 6, "contract: the men on the field are asked for once a count, when it begins (" + (f.Asked - 3) + " times for 6 counts)");
            });
            // ---- since my first battle against the agent (contract battle-first-battle, 11)

            Part("recorder.raw-sight", () =>
            {
                var f = new KitField(5);
                void Man(string at, int? sight, int times = 1) { for (int i = 0; i < times; i++) f.Men.Add(new KitMan { At = at, Kit = new BattleKit { Bow = sight != null, Arrows = sight != null ? 9 : 0, Step = 3, Sight = sight } }); }
                Man("t0f1", 0, 2); Man("t0f1", 1, 3); Man("t0f1", 3, 7); Man("t0f1", 4, 1); Man("t0f1", null, 11);
                Man("t0f1", 5, 2); Man("t0f1", -1, 2); Man("t0f1", 99, 1);   // answers nobody knows
                Man("t0f0", null, 4); Man("t1f1", 2, 6);
                f.Tick(1);
                BattleCountRow got = f.Count.Take();
                string S(string id) => got?.F != null && got.F.TryGetValue(id, out BattleKitRow r) ? r.Sight == null ? "null" : string.Join(" ", r.Sight) : "no row";
                Check(S("t0f1") == "2 3 0 7 1", "recorder.raw-sight: how often each of the game's five answers came, by its own number, and none is read into another; an answer outside 0 to 4 is left out (" + S("t0f1") + ")");
                Check(S("t0f0") == "0 0 0 0 0" && S("t1f1") == "0 0 6 0 0", "recorder.raw-sight: five numbers for each formation, also when nobody has a bow, and never one formation's with another's (" + S("t0f0") + "; " + S("t1f1") + ")");
            });
            Part("recorder.tidying-apart", () =>
            {
                foreach (var (ms, most, gc, over) in new[] { (5.0, 3.0, false, true), (3.0, 3.0, false, false), (2.9, 3.0, false, false), (45.4, 3.0, true, false), (3.1, 3.0, false, true), (0.0, 3.0, true, false) })
                    Check(BattleBudget.Over(ms, most, gc) == over, "recorder.tidying-apart: a snapshot of " + Say(ms) + " ms where " + Say(most) + " are allowed" + (gc ? ", in which the game tidied its memory" : "") + ": " + (over ? "over its time" : "not counted against the recorder"));
            });
            Part("recorder.heights", () =>
            {
                var frame = new BattleFrame { N = 1, T = 1, A = new List<float> { 10, 20, 0, 30, 40, 1 }, Az = new List<float> { 5.5f, 12 }, Gc = true };
                frame.F.Add(new BattleFormationRow { Id = "t0f0", Z = 240.7, Up = 22 });
                frame.F.Add(new BattleFormationRow { Id = "t0f1" });
                JObject o = JObject.Parse(Json.Line(frame));
                Check(o["az"] is JArray az && az.Count == 2 && Near((double)az[0], 5.5) && Near((double)az[1], 12) && (bool)o["gc"], "recorder.heights: the men's heights stand beside their places, in the same order, and that the memory was tidied (" + o["az"] + ", " + o["gc"] + ")");
                Check(Near((double)o["f"][0]["z"], 240.7) && (int)o["f"][0]["up"] == 22, "recorder.heights: each formation's height, and how many of it stand on the wall (" + o["f"][0]["z"] + ", " + o["f"][0]["up"] + ")");
                Check(((JObject)o["f"][1]).Property("z") == null && ((JObject)o["f"][1]).Property("up") == null && JObject.Parse(Json.Line(new BattleFrame { N = 2 })).Property("gc") == null, "contract, the recording: what isn't known, or isn't so, is left out");
            });
            Part("recorder.count-every", () =>
            {
                var f = new KitField(5);
                f.Add(2);
                f.Tick(0);
                BattleCountRow first = f.Count.Take();
                f.Tick(1);
                f.Tick(4.75);
                BattleCountRow early = f.Count.Take();
                f.Tick(5);
                BattleCountRow next = f.Count.Take();
                Check(Short(first) == "from 0 to 0, 2 men" && early == null && Short(next) == "from 5 to 5, 2 men", "recorder.count-every: a count that begins at second 0 is a count like any other (" + Short(first) + "; " + Short(early) + "; " + Short(next) + ")");
                foreach (double every in new[] { 1, 2.5, 60 })
                {
                    f = new KitField(every);
                    f.Add(2);
                    f.Tick(3);
                    f.Count.Take();
                    f.Tick(3 + every - 0.25);
                    early = f.Count.Take();
                    f.Tick(3 + every);
                    next = f.Count.Take();
                    Check(early == null && next != null && Near(next.From, 3 + every), "recorder.count-every: set to " + Say(every) + " seconds, the next count begins after " + Say(every) + " (" + Short(early) + "; " + Short(next) + ")");
                }
            });
            Part("contract", () =>
            {
                var f = new KitField(5);
                f.Add(2);
                f.Tick(1);
                f.Count.Take();
                f.Men.Clear();
                f.Tick(6);
                BattleCountRow empty = f.Count.Take();
                Check(empty != null && empty.Known && empty.F != null && empty.F.Count == 0 && Near(empty.From, 6) && Near(empty.To, 6), "contract: a later count that finds nobody on the field begins and ends at once, known and without a row (" + Short(empty) + ")");
                f.Add(2);
                Due(f, 7, "none", "after such an empty count too the next one waits its 5 seconds");
                Due(f, 11, "from 11 to 11, 2 men", "and then counts the men who came");
            });

            // ---- spread over the game's frames

            Part("recorder.count-spread", () =>
            {
                var f = new KitField(5);
                f.Add(7);
                f.Men[1].At = null;
                f.Men[2].Throws = true;
                f.Men[4].At = null;
                var each = new List<int>();
                bool soon = false;
                for (int i = 0; i < 7; i++)
                {
                    if (f.Count.Take() != null) soon = true;
                    each.Add(f.Tick(1 + i * 0.25, 1));
                }
                BattleCountRow got = f.Count.Take();
                Check(each.All(n => n == 1), "recorder.count-spread: with its time used up at once, a frame still takes one man and no more, also when he is gone or can't be read (" + string.Join(" ", each) + ")");
                Check(!soon && Short(got) == "from 1 to 2.5, 4 men", "recorder.count-spread: the count goes on in the next frames, ends in the frame of its last man, and says nothing before (" + (soon ? "gave one while it ran; " : "") + Short(got) + ")");
                Check(f.Read.Count == 7 && f.Read.Distinct().Count() == 7, "recorder.count-spread: each man is looked at once (" + f.Read.Count + " looks at " + f.Read.Distinct().Count() + " men)");

                f = new KitField(5);
                f.Add(20);
                each.Clear();
                foreach (int room in new[] { 3, 1, 8, 3, 5 }) each.Add(f.Tick(1 + each.Count * 0.25, room));
                got = f.Count.Take();
                Check(string.Join(" ", each) == "3 1 8 3 5" && Short(got) == "from 1 to 2, 20 men", "recorder.count-time: the time is looked at after every man, so each frame takes as many as fit (" + string.Join(" ", each) + "; " + Short(got) + ")");
                Check(f.Asked == 1, "contract: and the men are not asked for again while it runs (" + f.Asked + ")");
                Check(f.Tick(2.25) == 0 && f.Count.Take() == null, "recorder.count-spread: once it has ended nobody is looked at until the next is due");

                f = new KitField(5);
                f.Add(200);
                foreach (KitMan m in f.Men) m.At = null;
                int looks = f.Tick(1, 4);
                Check(looks == 4, "recorder.count-time: men who are gone take their time as well (" + looks + " looked at with time for 4)");
            });
            Part("recorder.count-meanwhile", () =>
            {
                var f = new KitField(5);
                f.Add(5, "t0f0");
                foreach (KitMan m in f.Men) m.Kit = new BattleKit { Bow = true, Arrows = 10, Step = 2 };
                f.Tick(1, 2);
                List<KitMan> done = f.Read.ToList();
                foreach (KitMan m in f.Men)
                {
                    m.At = done.Contains(m) ? "t0f9" : "t0f1";
                    m.Kit = new BattleKit { Bow = true, Arrows = 3, Step = 2 };
                }
                f.Tick(1.25, 1);
                KitMan fled = f.Men.First(m => !f.Read.Contains(m));
                fled.At = null;
                f.Tick(1.5);
                BattleCountRow got = f.Count.Take();
                string want = "from 1 to 1.5; t0f0: arrows 20, archers 2, dry 0, shields 0, spears 0, javelins 0, throwers 0, mounted 0, steps 0 0 2 0 0 0 0 0"
                              + "; t0f1: arrows 6, archers 2, dry 0, shields 0, spears 0, javelins 0, throwers 0, mounted 0, steps 0 0 2 0 0 0 0 0";
                Check(Told(got) == want, "recorder.count-meanwhile: a man is counted where he is and with what he has when his turn comes, whatever he does later; one who fled before his turn is missing (" + Told(got) + ")");

                // the game's own list of men changes while the count runs
                foreach (bool emptied in new[] { false, true })
                {
                    f = new KitField(5);
                    f.Add(8);
                    List<KitMan> then = f.Men.ToList();
                    f.Tick(1, 3);
                    if (emptied) f.Men.Clear();
                    else foreach (KitMan m in f.Read.Take(2).ToList()) f.Men.Remove(m);
                    f.Men.Insert(0, new KitMan { At = "t1f0" });
                    f.Add(2);
                    for (int i = 1; i <= 4; i++) f.Tick(1 + i * 0.25, 2);
                    got = f.Count.Take();
                    bool once = then.All(m => f.Read.Count(r => r == m) == 1), strangers = f.Read.Except(then).Any();
                    Check(once && !strangers && Short(got) == "from 1 to 1.75, 8 men", "recorder.count-meanwhile: " + (emptied ? "everybody leaves" : "men fall") + " and others arrive while it runs: those there at the beginning are each counted once, the others not ("
                          + (once ? "" : "somebody missed or twice; ") + (strangers ? "a newcomer counted; " : "") + Short(got) + ")");
                    int now = f.Men.Count;
                    f.Tick(6);
                    got = f.Count.Take();
                    Check(Short(got) == "from 6 to 6, " + now + " men", "recorder.count-meanwhile: the next count has the men who are there then (" + Short(got) + " of " + now + ")");
                }
            });

            // ---- a count that doesn't get done

            Part("recorder.count-dropped", () =>
            {
                var f = new KitField(5);
                f.Add(6);
                for (int t = 0; t < 5; t++) f.Tick(t, 1);
                BattleCountRow before = f.Count.Take();
                f.Add(1);
                int looks = f.Tick(5, 1);
                BattleCountRow got = f.Count.Take();
                Check(before == null && Short(got) == "from 0 to 5, not known", "recorder.count-dropped: one man short when the next is due, a count is not known as a whole and has no rows (" + Short(got) + ")");
                Check(looks == 1 && f.Asked == 2, "recorder.count-dropped: the next one begins in that same frame and takes its first man (" + looks + " looked at, men asked for " + f.Asked + " times)");
                f.Tick(6);
                got = f.Count.Take();
                Check(Short(got) == "from 5 to 6, 7 men", "recorder.count-dropped: it begins afresh, with nothing of the dropped one (" + Short(got) + ")");
                Due(f, 9.75, "none", "the one after it is due 5 seconds after it began, not sooner");
                Due(f, 10, "from 10 to 10, 7 men", "and then begins");

                f = new KitField(5);
                f.Add(5);
                for (int t = 0; t < 5; t++) f.Tick(t, 1);
                f.Tick(5, 1);
                got = f.Count.Take();
                Check(Short(got) == "from 0 to 4, 5 men", "recorder.count-dropped: a count whose last man came in the frame before the next was due is finished, though the time was used up (" + Short(got) + ")");

                f = new KitField(5);
                f.Add(6);
                f.Tick(0, 2);
                f.Tick(5.5);
                got = f.Count.Take();
                Check(Short(got) == "from 5.5 to 5.5, 6 men" && f.Count.Take() == null, "contract: dropped, and the next one done in the same frame: the newer is given (" + Short(got) + ")");

                f = new KitField(5);
                f.Add(9);
                var told = new List<string>();
                for (int t = 0; t <= 20; t++)
                {
                    f.Tick(t, 1);
                    BattleCountRow r = f.Count.Take();
                    if (r != null) told.Add(Short(r));
                }
                Check(string.Join("; ", told) == "from 0 to 5, not known; from 5 to 10, not known; from 10 to 15, not known; from 15 to 20, not known", "recorder.count-dropped: too slow every time, each count is dropped in its turn (" + string.Join("; ", told) + ")");
            });
            Part("recorder.counts-on", () =>
            {
                var f = new KitField(5);
                f.Add(4);
                f.Tick(1, 3);
                f.Count.End(2.5);
                BattleCountRow got = f.Count.Take();
                Check(Short(got) == "from 1 to 2.5, not known", "recorder.count-dropped: a count still running when the battle ends is not known (" + Short(got) + ")");
                f.Tick(3);
                f.Tick(6);
                f.Tick(20);
                got = f.Count.Take();
                Check(got == null, "recorder.counts-on: after the battle's end no count goes on or begins (" + Short(got) + ")");
                f.Count.End(21);
                Check(f.Count.Take() == null, "contract: an end told twice drops nothing more");

                f = new KitField(5);
                f.Add(4);
                f.Tick(1);
                f.Count.End(2.5);
                got = f.Count.Take();
                Check(Short(got) == "from 1 to 1, 4 men" && f.Count.Take() == null, "contract: a finished count not yet taken is still given after the battle's end (" + Short(got) + ")");

                f = new KitField(5);
                f.Add(4);
                f.Tick(1);
                f.Count.Take();
                f.Count.End(2.5);
                got = f.Count.Take();
                Check(got == null, "contract: with no count running the battle's end leaves none (" + Short(got) + ")");
                f = new KitField(5);
                f.Count.End(2.5);
                Check(f.Count.Take() == null, "contract: nor does it when no count ever began");

                f = new KitField(5);
                f.Add(4);
                f.Tick(1);
                f.Tick(6, 2);
                f.Count.End(6.25);
                got = f.Count.Take();
                Check(Short(got) == "from 6 to 6.25, not known" && f.Count.Take() == null, "contract: a finished count not taken, then one dropped at the end: the newer is given (" + Short(got) + ")");
            });

            // ---- each count is given once

            Part("recorder.count-written", () =>
            {
                var f = new KitField(5);
                BattleCountRow start = f.Count.Take();
                f.Add(3);
                f.Tick(1);
                BattleCountRow first = f.Count.Take(), again = f.Count.Take();
                string was = Told(first);
                Check(start == null && Short(first) == "from 1 to 1, 3 men" && again == null, "recorder.count-written: a count is given once (" + Short(start) + "; " + Short(first) + "; " + Short(again) + ")");
                foreach (KitMan m in f.Men) m.Kit = new BattleKit { Shield = true, Step = 7 };
                f.Tick(6);
                f.Tick(11);
                BattleCountRow next = f.Count.Take();
                Check(Short(next) == "from 11 to 11, 3 men" && f.Count.Take() == null, "contract: of two finished and not taken, the newer is given, and only that (" + Short(next) + ")");
                Check(Told(first) == was, "recorder.count-written: one already given keeps its numbers while the next are made (" + Told(first) + ")");
                f.Tick(16, 1);
                f.Tick(16.25, 1);
                BattleCountRow running = f.Count.Take();
                f.Tick(16.5, 1);
                next = f.Count.Take();
                Check(running == null && Short(next) == "from 16 to 16.5, 3 men", "recorder.count-written: asking while one runs gives none and doesn't disturb it (" + Short(running) + "; " + Short(next) + ")");
            });

            // ---- what couldn't be had

            Part("recorder.not-known", () =>
            {
                var f = new KitField(5);
                f.Add(3, "t0f0");
                f.Add(2, "t0f1");
                f.Men[0].Throws = f.Men[3].Throws = f.Men[4].Throws = true;
                f.Tick(1);
                BattleCountRow got = f.Count.Take();
                Check(Short(got) == "from 1 to 1, 2 men" && got.F.Keys.Single() == "t0f0", "contract: a man who can't be read is left out like one who is gone, and a formation of such men has no row (" + Told(got) + ")");
                foreach (KitMan m in f.Men) m.Throws = true;
                f.Tick(6, 3);
                BattleCountRow running = f.Count.Take();
                f.Tick(6.5, 3);
                got = f.Count.Take();
                Check(running == null && Short(got) == "from 6 to 6.5, not known", "recorder.not-known: when nobody at all could be read, the count isn't known and doesn't look like none (" + Short(got) + ")");
                foreach (KitMan m in f.Men) m.Throws = false;
                Due(f, 10.75, "none", "the next is due as usual after such a count");
                Due(f, 11, "from 11 to 11, 5 men", "and then counts");
                foreach (KitMan m in f.Men) m.At = null;
                f.Tick(16);
                got = f.Count.Take();
                Check(got != null && got.Known && got.F != null && got.F.Count == 0, "contract: when everybody is gone the count is known and has no rows (" + Short(got) + ")");

                f = new KitField(5);
                f.Add(3);
                f.AskThrows = true;
                f.Tick(1);
                got = f.Count.Take();
                Check(Short(got) == "from 1 to 1, not known", "recorder.not-known: when the men on the field can't be had, the count isn't known, and no error gets out (" + Short(got) + ")");
                f.AskThrows = false;
                Due(f, 5.75, "none", "after that the next one waits its 5 seconds");
                Check(f.Asked == 1, "contract: and the men are not asked for in between (" + f.Asked + ")");
                Due(f, 6, "from 6 to 6, 3 men", "and then counts");
                f.Tick(11, 1);
                f.AskThrows = true;
                f.Tick(16);
                got = f.Count.Take();
                Check(Short(got) == "from 16 to 16, not known" && f.Count.Take() == null, "recorder.not-known: the same when one was still running (" + Short(got) + ")");
                f.AskThrows = false;
                f.Tick(17);
                got = f.Count.Take();
                Check(got == null, "recorder.count-dropped: and nothing of that one goes on (" + Short(got) + ")");
            });

            // ---- the numbers

            Part("recorder.count", () =>
            {
                var f = new KitField(5);
                void Man(string at, int step, int arrows = 0, bool bow = false, bool shield = false, bool spear = false, int javelins = 0, bool mounted = false)
                    => f.Men.Add(new KitMan { At = at, Kit = new BattleKit { Bow = bow, Arrows = arrows, Shield = shield, Spear = spear, Javelins = javelins, Mounted = mounted, Step = step } });
                Man("t0f1", 3, arrows: 24, bow: true);
                Man("t0f1", 3, arrows: 1, bow: true, shield: true);
                Man("t0f1", 4, bow: true);
                Man("t0f1", 4, bow: true, javelins: 2);
                Man("t0f1", 0, arrows: 17);   // his bow is gone, his arrows are not
                Man("t1f8", 7, shield: true, spear: true, mounted: true);
                Man("t0f0", 7, shield: true, spear: true, javelins: 5);
                Man("t0f0", 1, shield: true, javelins: 1);
                Man("t0f0", 1, spear: true);
                Man("t0f0", 1);
                Man("t1f9", 6, mounted: true);
                Man("t0f1", 5, arrows: 30, bow: true, mounted: true);
                f.Tick(12.5, 5);
                f.Tick(12.75);
                BattleCountRow got = f.Count.Take();
                Check(got != null && got.Known && string.Join(" ", got.F.Keys.OrderBy(k => k, StringComparer.Ordinal)) == "t0f0 t0f1 t1f8 t1f9", "recorder.count: every formation of both sides has its own row, the general's and the guards' too (" + Short(got) + ": " + (got?.F == null ? "" : string.Join(" ", got.F.Keys)) + ")");
                string Row(string id) => got?.F != null && got.F.TryGetValue(id, out BattleKitRow r) ? Told(r) : "no row";
                Check(Row("t0f1").StartsWith("arrows 72, archers 5, dry 2,"), "recorder.counts-arrows: all arrows its men carry, the men with a bow, and those of them with nothing left, whatever they could still throw (" + Row("t0f1") + ")");
                Check(Row("t0f0").Contains("shields 2, ") && Row("t0f1").Contains("shields 1, "), "recorder.counts-shields: men who carry a shield (" + Row("t0f0") + ")");
                Check(Row("t0f0").Contains("spears 2, ") && Row("t1f9").Contains("spears 0, "), "recorder.counts-spears: men who have a spear; javelins are none (" + Row("t0f0") + ")");
                Check(Row("t0f0").Contains("javelins 6, throwers 2,") && Row("t0f1").Contains("javelins 2, throwers 1,"), "recorder.counts-javelins: thrown weapons added up, and the men who have any (" + Row("t0f0") + "; " + Row("t0f1") + ")");
                Check(Row("t1f8").Contains("mounted 1, ") && Row("t0f1").Contains("mounted 1, ") && Row("t0f0").Contains("mounted 0, "), "recorder.counts-riders: men mounted, each in his own formation (" + Row("t1f8") + ")");
                Check(Row("t0f0").EndsWith("steps 0 3 0 0 0 0 0 1") && Row("t0f1").EndsWith("steps 1 0 0 2 2 1 0 0") && Row("t1f9").EndsWith("steps 0 0 0 0 0 0 1 0"), "recorder.counts-training: men on each of the eight steps, step 0 first (" + Row("t0f0") + "; " + Row("t0f1") + ")");
                string want = "from 12.5 to 12.75; t0f0: arrows 0, archers 0, dry 0, shields 2, spears 2, javelins 6, throwers 2, mounted 0, steps 0 3 0 0 0 0 0 1"
                              + "; t0f1: arrows 72, archers 5, dry 2, shields 1, spears 0, javelins 2, throwers 1, mounted 1, steps 1 0 0 2 2 1 0 0"
                              + "; t1f8: arrows 0, archers 0, dry 0, shields 1, spears 1, javelins 0, throwers 0, mounted 1, steps 0 0 0 0 0 0 0 1"
                              + "; t1f9: arrows 0, archers 0, dry 0, shields 0, spears 0, javelins 0, throwers 0, mounted 1, steps 0 0 0 0 0 0 1 0";
                Check(Told(got) == want, "recorder.count: and every number of every row is right (" + Told(got) + ")");
            });

            // ---- long battles by chance, against a reckoning of its own from what the count asked for and was told

            foreach (double every in new[] { 1, 5, 7.5 }) Part("recorder.count", () =>
            {
                string wrong = ByChance(every, 6000, out int finished, out int dropped, out int failed);
                Check(wrong == null && finished > 50 && dropped > 50 && failed > 5, "recorder.count: a long battle by chance, a count every " + Say(every) + " seconds: each count begins, goes on, ends and is dropped when it should, with the right numbers ("
                      + (wrong ?? finished + " finished, " + dropped + " dropped, " + failed + " without the men") + ")");
            });

            // ---- as the file has it

            Part("contract", () =>
            {
                string dir = Path.Combine(root, "battle-counts");
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
                var header = new BattleHeader { Kind = "field", Scene = "scn_test", Hz = 2 };
                header.Teams.Add(new BattleTeamRow { Team = 0, Side = "attacker", Role = "player", Men = 100 });
                header.Teams.Add(new BattleTeamRow { Team = 1, Side = "defender", Role = "enemy", Men = 100 });
                string path = BattleLog.Start(dir, header, new DateTime(2026, 12, 25, 18, 0, 0));
                var f = new KitField(5);
                f.Men.Add(new KitMan { At = "t0f0", Kit = new BattleKit { Shield = true, Javelins = 4, Step = 3 } });
                f.Men.Add(new KitMan { At = "t1f8", Kit = new BattleKit { Mounted = true, Spear = true, Bow = true, Arrows = 9, Step = 7 } });
                f.Tick(12.5, 1);
                f.Tick(12.75, 1);
                BattleLog.Add(new BattleFrame { N = 1, T = 13, ToCome = new Dictionary<string, int> { ["attacker"] = 0, ["defender"] = 345 }, Count = f.Count.Take() });
                BattleLog.Add(new BattleFrame { N = 2, T = 13.5, Count = f.Count.Take() });
                f.Tick(17.5, 1);
                f.Tick(22.5, 1);
                BattleLog.Add(new BattleFrame { N = 3, T = 23, ToCome = new Dictionary<string, int> { ["attacker"] = -1, ["defender"] = 0 }, Count = f.Count.Take() });
                f.Tick(23.25, 1);
                f.Count.Take();
                f.Men.Clear();
                f.Tick(27.5);
                BattleLog.Add(new BattleFrame { N = 4, T = 28, Count = f.Count.Take() });
                BattleLog.Finish(new BattleRecordEnd { T = 28, Frames = 4 });
                JObject[] lines = File.ReadAllLines(path).Select(JObject.Parse).ToArray();
                JToken full = lines[1]["count"], dropped = lines[3]["count"], empty = lines[4]["count"];
                string Names(JToken o) => o is JObject j ? string.Join(" ", j.Properties().Select(p => p.Name).OrderBy(p => p, StringComparer.Ordinal)) : "nothing";
                string Flat(JToken o) => o?.ToString(Newtonsoft.Json.Formatting.None) ?? "nothing";

                Check((int)lines[0]["version"] == 5, "contract, the recording: a new recording's header is version 5 (" + lines[0]["version"] + ")");
                Check(Names(full) == "f from known to" && (double)full["from"] == 12.5 && (double)full["to"] == 12.75 && (bool)full["known"], "recorder.count-written: a finished count says when it began and when it ended (" + Flat(full) + ")");
                Check(Names(full["f"]) == "t0f0 t1f8", "recorder.count-written: a row for each formation, by the id the frame has for it (" + Names(full["f"]) + ")");
                const string fields = "archers arrows dry javelins mounted shields sight spears steps throwers";
                JToken foot = full["f"]?["t0f0"], horse = full["f"]?["t1f8"];
                Check(Names(foot) == fields && Names(horse) == fields, "recorder.not-known: every number is written, also when it is 0, so that a missing one never stands for none (" + Names(foot) + ")");
                Check((int)foot["arrows"] == 0 && (int)foot["archers"] == 0 && (int)foot["dry"] == 0 && (int)foot["shields"] == 1 && (int)foot["spears"] == 0 && (int)foot["javelins"] == 4 && (int)foot["throwers"] == 1 && (int)foot["mounted"] == 0
                      && (int)horse["arrows"] == 9 && (int)horse["archers"] == 1 && (int)horse["spears"] == 1 && (int)horse["mounted"] == 1, "contract: each number under its own name (" + Flat(full["f"]) + ")");
                Check(Flat(foot["steps"]) == "[0,0,0,1,0,0,0,0]" && Flat(horse["steps"]) == "[0,0,0,0,0,0,0,1]", "recorder.counts-training: eight steps, step 0 first (" + Flat(foot["steps"]) + ")");
                Check(lines[2].Property("count") == null, "recorder.count-written: a snapshot with no new count carries none (" + Flat(lines[2]["count"]) + ")");
                Check(Names(dropped) == "from known to" && (double)dropped["from"] == 17.5 && (double)dropped["to"] == 22.5 && !(bool)dropped["known"], "recorder.count-dropped: a dropped one says so, and has no rows (" + Flat(dropped) + ")");
                Check(Names(empty) == "f from known to" && (bool)empty["known"] && Names(empty["f"]) == "", "contract: one that found nobody is known, with rows that are empty (" + Flat(empty) + ")");
                Check(Flat(lines[1]["to_come"]["attacker"]) == "0" && Flat(lines[1]["to_come"]["defender"]) == "345" && Flat(lines[3]["to_come"]["attacker"]) == "-1" && Flat(lines[3]["to_come"]["defender"]) == "0",
                      "recorder.notes-men-to-come: men still to come, by side; none is 0 and not known is -1 (" + Flat(lines[1]["to_come"]) + ", " + Flat(lines[3]["to_come"]) + ")");
                Check(new[] { 2, 4 }.All(i => Names(lines[i]["to_come"]) == "attacker defender" && (int)lines[i]["to_come"]["attacker"] == -1 && (int)lines[i]["to_come"]["defender"] == -1),
                      "recorder.not-known: a snapshot nobody gave these numbers says not known for both sides (" + Flat(lines[2]["to_come"]) + ")");
            });
            Part("contract", () =>
            {
                BattleFrame a = new BattleFrame(), b = new BattleFrame();
                a.ToCome["attacker"] = 7;
                Check(b.ToCome["attacker"] == -1 && new BattleFrame().ToCome["attacker"] == -1 && b.Count == null, "contract: each new frame has numbers of its own (" + b.ToCome["attacker"] + ")");
            });
        }

        // ---- the made-up field

        private sealed class KitMan
        {
            /// <summary>His formation; null when he is gone.</summary>
            public string At;
            public BattleKit Kit;
            /// <summary>He can't be read.</summary>
            public bool Throws;
        }

        /// <summary>A field of made-up men and the count that goes over them, with a note of all it asks for.</summary>
        private sealed class KitField
        {
            public readonly BattleKitCount<KitMan> Count;
            /// <summary>The men on the field; the count is handed this very list, which goes on changing as the game's does.</summary>
            public readonly List<KitMan> Men = new List<KitMan>();
            public readonly List<KitMan> Read = new List<KitMan>();
            public int Asked;
            public bool AskThrows;

            public KitField(double every) { Count = new BattleKitCount<KitMan>(every); }

            public void Add(int men, string at = "t0f0")
            {
                for (int i = 0; i < men; i++) Men.Add(new KitMan { At = at, Kit = new BattleKit { Step = 3 } });
            }

            /// <summary>One frame of the game with time for so many men; how many were looked at.</summary>
            public int Tick(double t, int room = int.MaxValue)
            {
                int before = Read.Count, left = room;
                Count.Tick(t, () =>
                {
                    Asked++;
                    if (AskThrows) throw new InvalidOperationException("the men can't be had");
                    return Men;
                }, m =>
                {
                    Read.Add(m);
                    if (m.Throws) throw new InvalidOperationException("he can't be read");
                    if (m.At == null) return null;
                    return new KeyValuePair<string, BattleKit>(m.At, m.Kit);
                }, () => --left > 0);
                return Read.Count - before;
            }
        }

        private static void Due(KitField f, double t, string want, string what)
        {
            f.Tick(t);
            string got = Short(f.Count.Take());
            Check(got == want, "recorder.counts-on: " + what + " (at " + Say(t) + ": " + got + ")");
        }

        private static string ByChance(double every, int frames, out int finished, out int dropped, out int failed)
        {
            finished = dropped = failed = 0;
            var chance = new Random(20261225 + (int)every);
            string[] at = { "t0f0", "t0f1", "t0f9", "t1f0", "t1f5", "t1f8" };
            var f = new KitField(every);
            KitMan Someone() => new KitMan { At = at[chance.Next(at.Length)], Kit = new BattleKit { Bow = chance.Next(3) == 0, Arrows = chance.Next(4) == 0 ? chance.Next(30) : 0, Shield = chance.Next(2) == 0, Spear = chance.Next(3) == 0,
                Javelins = chance.Next(5) == 0 ? chance.Next(1, 6) : 0, Mounted = chance.Next(4) == 0, Step = chance.Next(8) }, Throws = chance.Next(12) == 0 };

            double t = 0, began = double.NaN;
            List<KitMan> left = null;   // of the count that runs: the men still to be looked at
            SortedDictionary<string, BattleKitRow> rows = null;
            int counted = 0, gone = 0;
            string last = "none";       // what Take should give; null when either answer will do
            for (int frame = 1; frame <= frames; frame++)
            {
                t += chance.Next(1, 5) / 4.0;
                int size = frame / 100 % 5 == 4 ? 0 : 30;   // now and then the field empties
                for (int i = chance.Next(4); i > 0 && f.Men.Count < size; i--) f.Men.Insert(chance.Next(f.Men.Count + 1), Someone());
                for (int i = chance.Next(size == 0 ? 8 : 3); i > 0 && f.Men.Count > 0; i--)
                {
                    KitMan falls = f.Men[chance.Next(f.Men.Count)];
                    falls.At = null;
                    f.Men.Remove(falls);
                }
                if (f.Men.Count > 0) f.Men[chance.Next(f.Men.Count)].At = at[chance.Next(at.Length)];

                bool begins = double.IsNaN(began) || t >= began + every;
                f.AskThrows = begins && chance.Next(12) == 0;
                int asked = f.Asked, read = f.Read.Count, room = chance.Next(1, frame / 300 % 2 == 0 ? 4 : 16);
                List<KitMan> men = f.Men.ToList();
                f.Tick(t, room);
                if (f.Asked - asked != (begins ? 1 : 0)) return "at " + Say(t) + " the men were asked for " + (f.Asked - asked) + " times" + (begins ? ", though a count was due" : ", though none was due");
                if (begins)
                {
                    if (left != null) { last = "from " + Say(began) + " to " + Say(t) + ", not known"; dropped++; }
                    left = null;
                    if (f.AskThrows) { began = t; last = "from " + Say(t) + " to " + Say(t) + ", not known"; failed++; }
                    else if (men.Count > 0) { began = t; left = men; rows = new SortedDictionary<string, BattleKitRow>(StringComparer.Ordinal); counted = gone = 0; }
                    else if (!double.IsNaN(began)) { began = t; last = "from " + Say(t) + " to " + Say(t); finished++; }
                }
                List<KitMan> looked = f.Read.Skip(read).ToList();
                if (looked.Count != Math.Min(room, left?.Count ?? 0)) return "at " + Say(t) + " " + looked.Count + " men were looked at, with time for " + room + " and " + (left?.Count ?? 0) + " to go";
                foreach (KitMan m in looked)
                {
                    if (!left.Remove(m)) return "at " + Say(t) + " a man was looked at who was not to be";
                    if (m.Throws) continue;
                    if (m.At == null) { gone++; continue; }
                    counted++;
                    if (!rows.TryGetValue(m.At, out BattleKitRow r)) rows[m.At] = r = new BattleKitRow { Steps = new int[8] };
                    r.Arrows += m.Kit.Arrows;
                    r.Archers += m.Kit.Bow ? 1 : 0;
                    r.Dry += m.Kit.Bow && m.Kit.Arrows == 0 ? 1 : 0;
                    r.Shields += m.Kit.Shield ? 1 : 0;
                    r.Spears += m.Kit.Spear ? 1 : 0;
                    r.Javelins += m.Kit.Javelins;
                    r.Throwers += m.Kit.Javelins > 0 ? 1 : 0;
                    r.Mounted += m.Kit.Mounted ? 1 : 0;
                    r.Steps[m.Kit.Step]++;
                }
                if (left != null && left.Count == 0)
                {
                    left = null;
                    finished++;
                    string span = "from " + Say(began) + " to " + Say(t);
                    last = counted > 0 || gone == men.Count ? span + string.Concat(rows.Select(r => "; " + r.Key + ": " + Told(r.Value))) : gone == 0 ? span + ", not known" : null;
                }
                if (chance.Next(6) == 0)
                {
                    BattleCountRow got = f.Count.Take();
                    string told = got == null ? "none" : got.Known ? Told(got) : Short(got);
                    if (last != null && told != last) return "at " + Say(t) + " it gave " + told + " and not " + last;
                    last = "none";
                }
            }
            return null;
        }

        private static bool Near(double a, double b) => Math.Abs(a - b) < 0.006;   // the recorder writes battle time to the hundredth

        private static string Say(double x) => Math.Round(x, 2, MidpointRounding.AwayFromZero).ToString("0.##", CultureInfo.InvariantCulture);

        /// <summary>A count's times and how many men it has, by the steps they stand on.</summary>
        private static string Short(BattleCountRow r)
        {
            if (r == null) return "none";
            string span = "from " + Say(r.From) + " to " + Say(r.To);
            if (!r.Known) return span + (r.F == null ? ", not known" : ", not known, but with rows");
            return r.F == null ? span + ", known, but no rows" : span + ", " + r.F.Values.Sum(k => k.Steps?.Sum() ?? 0) + " men";
        }

        private static string Told(BattleCountRow r)
            => r?.F == null ? Short(r) : "from " + Say(r.From) + " to " + Say(r.To) + string.Concat(r.F.OrderBy(k => k.Key, StringComparer.Ordinal).Select(k => "; " + k.Key + ": " + Told(k.Value)));

        private static string Told(BattleKitRow r)
            => "arrows " + r.Arrows + ", archers " + r.Archers + ", dry " + r.Dry + ", shields " + r.Shields + ", spears " + r.Spears + ", javelins " + r.Javelins + ", throwers " + r.Throwers + ", mounted " + r.Mounted
               + ", steps " + (r.Steps == null ? "none" : string.Join(" ", r.Steps));
    }
}
