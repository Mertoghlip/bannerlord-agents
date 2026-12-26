using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using BannerlordAgents.Battle;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// The units battle-safety and battle-loading (ontology/contracts/battle-loading.md): the battle goes on by itself whatever the agent, its program or the files between them do. Who leads the enemy's army,
        /// how long the loading picture may wait, the files, the settings, and which battles it joins. Written from the entries and the contract alone; each check begins with the id of the entry it tests.
        /// </summary>
        private static void BattleSafetyUnitTests(string root)
        {
            new BattleOptionsBench().Run();
            new BattleSafetyBench(Path.Combine(root, "battle_safety")).Run();
        }

        private sealed class BattleSafetyBench
        {
            private const double Longest = 180, InAll = 420, ForMen = 20, Fresh = 15;
            private const int Most = 3;
            private readonly string _root;
            private int _folders;

            public BattleSafetyBench(string root) { _root = root; }

            public void Run()
            {
                foreach (Action part in new Action[] { InTheBeginning, HandedBack, LostAnswers, Errors, MyKeyAndTheEnd, Waits, WaitEnds, WaitNeverHangs, AnyOrder, Room, NamesOfFiles, Writes, WritesWhole, CantWrite, Answers, BrokenAnswers, LockedAnswers })
                {
                    // one part that throws doesn't stop the others: nothing in these classes may throw
                    try { part(); }
                    catch (Exception e) { Check(false, "contract: nothing here throws, but " + part.Method.Name + " ended with " + e.GetType().Name + ": " + e.Message + " " + (e.StackTrace ?? "").Split('\n').FirstOrDefault()?.Trim()); }
                }
            }

            // ---------- who leads ----------

            private static BattleLead New() => new BattleLead(Longest, InAll, ForMen, Most);
            private static BattleLead Leading() { BattleLead l = New(); l.Carried(); return l; }
            private static string State(BattleLead l) => (l.Leads ? "leads" : "doesn't lead") + (l.Out ? ", out" : "") + (l.Decided ? ", decided" : "") + (l.Takes ? ", takes answers" : ", takes none") + (l.Why == null ? "" : ", back: " + l.Why);

            private void InTheBeginning()
            {
                BattleLead l = New();
                Check(!l.Leads && !l.Out && !l.Decided && l.Takes && l.Why == null && l.WaitOver == null, "battle-words.leads: in the beginning the game's AI leads, and an answer may come (" + State(l) + ")");
                l.Carried();
                Check(l.Leads && l.Takes && l.Why == null, "battle-words.leads: once an answer has been carried out the agent leads (" + State(l) + ")");
                l.Carried();
                Check(l.Leads, "battle-words.leads: and goes on leading with the next (" + State(l) + ")");
            }

            /// <summary>Silent, or its program gone: the army goes back at once, and its next answer that is carried out makes it lead again.</summary>
            private void HandedBack()
            {
                foreach (var (what, entry, back) in new (string, string, Func<BattleLead, bool>)[] { ("a wake stayed unanswered too long", "battle-talk.silent", l => l.Silent()), ("its program is gone", "battle-safety.gone-in-a-fight", l => l.RoomGone()), ("another reason", "battle-orders.given-back", l => l.Back("the plan can't be put aside", false)) })
                {
                    BattleLead l = Leading();
                    bool now = back(l);
                    Check(now && !l.Leads && !l.Out && l.Takes && !string.IsNullOrWhiteSpace(l.Why), entry + ": " + what + " while it leads: the army goes back now, and the reason is kept (" + now + "; " + State(l) + ")");
                    bool again = back(l);
                    Check(!again && !l.Leads && l.Takes, entry + ": " + what + ", and it doesn't lead any more: nothing to hand back (" + again + "; " + State(l) + ")");
                    l.Carried();
                    Check(l.Leads, "battle-talk.silent: its next answer that is carried out makes it lead again (" + State(l) + ")");
                    for (int i = 0; i < 10; i++) { back(l); l.Carried(); }
                    Check(l.Leads && !l.Out, entry + ": however often that happens, it isn't out for the battle by it (" + State(l) + ")");
                    BattleLead never = New();
                    Check(!back(never) && !never.Leads && never.Takes, entry + ": " + what + " before it ever led: nothing to hand back, and an answer may still come (" + State(never) + ")");
                }
                BattleLead why = Leading();
                why.Back("the plan can't be put aside", false);
                Check(why.Why.Contains("the plan can't be put aside"), "contract: the reason given is the reason kept (" + why.Why + ")");
                why.Carried();
                why.Silent();
                Check(!why.Why.Contains("the plan can't be put aside"), "contract: and the last reason counts (" + why.Why + ")");
                BattleLead good = Leading();
                bool led = good.Back("no use", true);
                good.Carried();
                Check(led && good.Out && !good.Leads && !good.Takes, "battle-orders.given-back: handed back for good: no answer makes it lead again in this battle (" + State(good) + ")");
            }

            /// <summary>An answer that never came, or that nobody can read. One changes nothing; the second in a row hands the army back.</summary>
            private void LostAnswers()
            {
                BattleLead l = Leading();
                bool one = l.Lost("answer 4 never came");
                Check(!one && l.Leads && l.Takes && !l.Out && l.Why == null, "contract, lost answers: one lost answer changes nothing: the agent leads on, its orders stay in force, and no reason is noted (" + one + "; " + State(l) + ")");
                bool two = l.Lost("answer 5 can't be read");
                Check(two && !l.Leads && l.Takes && !l.Out && (l.Why ?? "").Contains("answer 5 can't be read"), "contract, lost answers: the second in a row: the army goes back now, with its reason, and an answer may still come (" + two + "; " + State(l) + ")");
                bool three = l.Lost("answer 6 never came");
                Check(!three && !l.Leads && l.Takes && !l.Out, "contract, lost answers: a third while it doesn't lead: nothing to hand back (" + three + "; " + State(l) + ")");
                l.Heard();
                Check(!l.Leads, "contract, lost answers: an answer that could be read but ordered nothing doesn't make it lead (" + State(l) + ")");
                l.Carried();
                bool after = l.Lost("answer 8 never came");
                Check(!after && l.Leads, "contract, lost answers: its next answer is heard and carried out: it leads again, and the count begins anew (" + after + "; " + State(l) + ")");
                l.Heard();
                bool between = l.Lost("answer 10 never came");
                l.Heard();
                bool between2 = l.Lost("answer 12 never came");
                Check(!between && !between2 && l.Leads, "contract, lost answers: lost, heard, lost, heard, lost: never two in a row, so it leads on, also when what was heard ordered nothing (" + between + ", " + between2 + "; " + State(l) + ")");
                Check(l.Lost("answer 13 never came") && !l.Leads, "contract, lost answers: and the next one lost is the second in a row (" + State(l) + ")");
                l.Carried();
                Check(l.Leads && l.Lost("answer 14 never came") && !l.Leads, "contract, lost answers: it leads again without any answer heard since: every further lost one hands the army back at once (" + State(l) + ")");

                for (int i = 0; i < 10; i++) { l.Heard(); l.Carried(); l.Lost("x"); l.Lost("y"); }
                l.Heard();
                l.Carried();
                Check(l.Leads && !l.Out && l.Takes, "contract, lost answers: however often that happens, it isn't out for the battle by it: lost answers are no errors of ours (" + State(l) + ")");

                BattleLead never = New();
                bool a = never.Lost("one"), b = never.Lost("two");
                Check(!a && !b && !never.Leads && never.Takes && !never.Out, "contract, lost answers: two before it ever led: nothing to hand back, and an answer may still come (" + a + ", " + b + "; " + State(never) + ")");
                BattleLead soon = New();
                soon.Lost("one");
                soon.Heard();
                soon.Carried();
                Check(!soon.Lost("two") && soon.Leads, "contract, lost answers: one lost before its first answer doesn't count any more after it (" + State(soon) + ")");

                foreach (int most in new[] { 1, 3 })
                {
                    var given = new BattleLead(Longest, InAll, ForMen, Most, most);
                    given.Carried();
                    int at = 0;
                    for (int i = 1; i <= 5 && at == 0; i++) if (given.Lost("answer " + i)) at = i;
                    Check(at == most && !given.Leads, "contract, lost answers: how many it takes is the number given: " + most + " (the army went back at number " + at + ")");
                }
                BattleLead key = Leading(), over = Leading(), gone = Leading();
                key.MyKey();
                over.Decide();
                gone.Back("no use", true);
                foreach (BattleLead done in new[] { key, over, gone }) { done.Lost("x"); done.Heard(); done.Carried(); }
                Check(!key.Lost("y") && !over.Lost("y") && !gone.Lost("y") && !key.Leads && !over.Leads && !gone.Leads && !key.Takes && !over.Takes && !gone.Takes, "contract, lost answers: once it is out or the battle is decided, neither a lost nor a heard answer changes that ("
                      + State(key) + " | " + State(over) + " | " + State(gone) + ")");
                BattleLead dumb = Leading();
                dumb.Lost(null);
                Check(dumb.Lost(null) && !dumb.Leads && !string.IsNullOrWhiteSpace(dumb.Why), "contract, lost answers: lost without a reason given is lost all the same, and some reason is noted (" + State(dumb) + ")");
            }

            private void Errors()
            {
                BattleLead l = Leading();
                bool first = l.Error("reading the rules: index out of range");
                Check(first && !l.Leads && !l.Out && l.Takes && l.Why.Contains("index out of range"), "battle-safety.error: an error of ours while it leads: the army goes back, and the reason names the error (" + State(l) + ")");
                l.Carried();
                bool second = l.Error("two");
                Check(second && !l.Leads && !l.Out, "battle-safety.error: its next answer makes it lead again, and the second error hands the army back again (" + State(l) + ")");
                l.Carried();
                bool third = l.Error("three");
                l.Carried();
                Check(third && l.Out && !l.Leads && !l.Takes, "battle-safety.out: after the third it is out for this battle, whatever answers come (" + State(l) + ")");
                bool more = l.Error("four");
                Check(!more && l.Out, "battle-safety.out: a fourth changes nothing (" + State(l) + ")");
                // also those before it leads count, and true only says that it led
                BattleLead early = New();
                bool a = early.Error("one"), b = early.Error("two");
                bool stillIn = early.Takes && !early.Out;
                early.Carried();
                bool c = early.Error("three");
                Check(!a && !b && stillIn && c && early.Out, "battle-safety.errors-most: errors before it leads count too: two of them and a third while it leads, and it is out (" + State(early) + ")");
                BattleLead one = new BattleLead(Longest, InAll, ForMen, 1);
                one.Carried();
                one.Error("x");
                Check(one.Out, "battle-safety.errors-most: how many it takes is the number given: with 1 the first puts it out (" + State(one) + ")");
                BattleLead none = Leading();
                none.Error(null);
                Check(!none.Leads && !string.IsNullOrWhiteSpace(none.Why), "battle-safety.error: an error without a text is an error all the same (" + State(none) + ")");
            }

            private void MyKeyAndTheEnd()
            {
                foreach (bool leads in new[] { true, false })
                {
                    BattleLead l = leads ? Leading() : New();
                    bool now = l.MyKey();
                    l.Carried();
                    Check(now == leads && l.Out && !l.Leads && !l.Takes, "battle-safety.my-key: it puts the agent out for this battle at once, " + (leads ? "and the army goes back" : "also before it leads") + " (" + now + "; " + State(l) + ")");
                    BattleLead d = leads ? Leading() : New();
                    bool over = d.Decide();
                    d.Carried();
                    Check(over == leads && d.Decided && !d.Leads && !d.Takes, "battle-orders.battle-over: the battle is decided: the agent no longer leads, and an answer that comes later is only written down (" + over + "; " + State(d) + ")");
                    Check(!d.Decide() && !d.Silent() && !d.RoomGone() && !d.Error("x") && !d.MyKey(), "battle-orders.battle-over: after that nothing has to be handed back any more (" + State(d) + ")");
                }
            }

            // ---------- the loading picture ----------

            private static bool Keep(BattleLead l, bool men, double waited, double inAll, bool ready = false, bool gone = false, bool byMe = false) => l.KeepLoading(men, waited, inAll, ready, gone, byMe);

            private void Waits()
            {
                foreach (var (men, waited, inAll, keeps, what) in new[]
                {
                    (false, 0.0, 30.0, true, "the picture has just asked, and the armies are not there yet"), (false, 19.0, 60.0, true, "the armies have taken 19 seconds to come onto the field"), (false, 21.0, 60.0, false, "the armies don't come onto the field within 20 seconds"),
                    (true, 0.0, 60.0, true, "both armies stand there, and the agent thinks"), (true, 21.0, 90.0, true, "it has thought for 21 seconds"), (true, 179.0, 300.0, true, "it has thought for 179 seconds"), (true, 181.0, 300.0, false, "it has thought for 181 seconds, longer than the longest wait"),
                    (true, 5.0, 419.0, true, "the battle opened 419 seconds ago"), (true, 5.0, 421.0, false, "the battle opened 421 seconds ago, whatever has happened since"), (false, 5.0, 421.0, false, "the same before the armies are there")
                })
                {
                    BattleLead l = New();
                    bool got = Keep(l, men, waited, inAll);
                    Check(got == keeps && (l.WaitOver == null) == keeps, "battle-placing.waits: " + what + ": the loading " + (keeps ? "still waits" : "goes on, and the reason is kept") + " (" + (got ? "waits" : "goes on: " + l.WaitOver) + ")");
                }
                // the armies come late, and then the agent has its whole time
                BattleLead late = New();
                Check(Keep(late, false, 0, 100) && Keep(late, false, 15, 115) && Keep(late, true, 0, 116) && Keep(late, true, 150, 266) && !Keep(late, true, 181, 297), "battle-placing.longest-wait: it runs from when both armies stand on the field, not from when the picture first asked (" + (late.WaitOver ?? "still waits") + ")");
                BattleLead other = new BattleLead(60, 100, 5, Most);
                Check(Keep(other, true, 59, 90) && !Keep(new BattleLead(60, 100, 5, Most), true, 61, 90) && !Keep(new BattleLead(60, 100, 5, Most), true, 10, 101) && !Keep(new BattleLead(60, 100, 5, Most), false, 6, 20), "battle-placing.longest-wait: the limits are the numbers given");
            }

            private void WaitEnds()
            {
                foreach (var (what, ask) in new (string, Func<BattleLead, bool>)[] { ("the plan is there and the men are set down", l => Keep(l, true, 10, 60, ready: true)), ("its program is gone", l => Keep(l, true, 10, 60, gone: true)), ("an error of ours", l => { l.Error("x"); return Keep(l, true, 10, 60); }), ("an error of ours before the armies are there", l => { l.Error("x"); return Keep(l, false, 2, 60); }), ("its program is gone before the armies are there", l => Keep(l, false, 2, 60, gone: true)),
                                                                                     ("my key ends the wait", l => Keep(l, true, 10, 60, byMe: true)), ("my key ends the wait before the armies are there", l => Keep(l, false, 2, 60, byMe: true)) })
                {
                    BattleLead l = New();
                    bool before = Keep(l, false, 0, 40), now = ask(l), after = Keep(l, true, 11, 61);
                    Check(before && !now && !after && !string.IsNullOrWhiteSpace(l.WaitOver), "battle-placing.waits: " + what + ": the loading goes on at once, and never waits again in this battle (" + (l.WaitOver ?? "it still waits") + ")");
                }
                // which of them it was stays known
                BattleLead ready = New(), key = New(), gone = New(), time = New();
                Keep(ready, true, 1, 2, ready: true); Keep(key, true, 1, 2, byMe: true); Keep(gone, true, 1, 2, gone: true); Keep(time, true, 200, 210);
                string[] why = { ready.WaitOver, key.WaitOver, gone.WaitOver, time.WaitOver };
                Check(why.All(w => !string.IsNullOrWhiteSpace(w)) && why.Distinct().Count() == 4, "contract: why the loading stopped waiting: a reason of its own for the plan, my key, the program and the time (" + string.Join(" / ", why) + ")");
                string first = time.WaitOver;
                Keep(time, true, 201, 211, ready: true);
                Check(time.WaitOver == first, "contract: the reason stays the first one (" + time.WaitOver + ")");
                // the wait is over for time; the agent may still lead with an answer that comes later
                time.Carried();
                Check(time.Leads, "battle-placing.no-jumping: an answer after the wait is over is still taken (" + State(time) + ")");
            }

            /// <summary>Whatever goes wrong, the picture doesn't wait for ever.</summary>
            private void WaitNeverHangs()
            {
                foreach (var (what, put) in new (string, Action<BattleLead>)[] { ("three errors of ours", l => { l.Error("a"); l.Error("b"); l.Error("c"); }), ("my key, which puts the agent out", l => l.MyKey()), ("the army handed back for good", l => l.Back("x", true)), ("the battle decided", l => l.Decide()) })
                {
                    BattleLead l = New();
                    put(l);
                    Check(!Keep(l, true, 1, 30), "battle-safety.out: " + what + ": the agent can't lead any more, so the loading doesn't wait for it (" + (l.WaitOver ?? "it waits") + ")");
                }
                foreach (var (waited, inAll) in new[] { (double.NaN, 500.0), (500.0, double.NaN), (double.PositiveInfinity, 10.0), (10.0, double.PositiveInfinity), (-5.0, 500.0) })
                {
                    BattleLead l = New();
                    Check(!Keep(l, true, waited, inAll), "battle-safety.hold-ends: a clock that gives " + waited + " and " + inAll + " seconds: one of the two is over its limit, and that is enough (" + (l.WaitOver ?? "it waits") + ")");
                }
                BattleLead both = New();
                Check(!Keep(both, true, double.NaN, double.NaN), "battle-safety.hold-ends: when no clock gives a time the loading doesn't wait at all (" + (both.WaitOver ?? "it waits") + ")");
                // second by second
                BattleLead run = New();
                int waits = 0;
                for (double t = 0; t < 2000; t++) if (Keep(run, t >= 12, t >= 12 ? t - 12 : t, 45 + t)) waits++;
                Check(waits >= 12 + 179 && waits <= 12 + 182, "battle-placing.waits: asked every second and never answered, the loading waits " + waits + " seconds: 12 for the armies and 180 for the agent");
            }

            /// <summary>By chance, long rows of whatever can happen: the few things that must always hold.</summary>
            private void AnyOrder()
            {
                var dice = new Random(3112);
                string wrong = null;
                for (int run = 0; run < 400 && wrong == null; run++)
                {
                    BattleLead l = New();
                    bool leads = false, isOut = false, over = false, stopped = false;
                    int errors = 0;
                    var did = new List<string>();
                    for (int i = 0; i < 25 && wrong == null; i++)
                    {
                        int what = dice.Next(8);
                        bool had = leads, said = had;
                        did.Add(new[] { "carried", "silent", "room gone", "error", "my key", "decided", "back", "loading" }[what]);
                        if (what == 4 && dice.Next(4) > 0 || what == 5 && dice.Next(4) > 0) { did.RemoveAt(did.Count - 1); continue; }   // seldom, or every row ends early
                        switch (what)
                        {
                            case 0: l.Carried(); leads = !isOut && !over; said = leads; break;
                            case 1: said = l.Silent(); leads = false; break;
                            case 2: said = l.RoomGone(); leads = false; break;
                            case 3: said = l.Error("e"); leads = false; stopped = true; if (++errors >= Most) isOut = true; break;
                            case 4: said = l.MyKey(); leads = false; isOut = true; break;
                            case 5: said = l.Decide(); leads = false; over = true; break;
                            case 6: said = l.Back("b", false); leads = false; break;
                            default: bool keeps = Keep(l, true, 1, 2, ready: dice.Next(5) == 0); if (stopped && keeps) wrong = "it waited again"; stopped |= !keeps; break;
                        }
                        if (what >= 1 && what <= 6 && said != had) wrong = "said " + said + " though it " + (had ? "led" : "didn't lead");
                        if (l.Leads != leads || l.Decided != over || isOut && !l.Out || l.Out && !isOut && !over || l.Takes != (!isOut && !over)) wrong = State(l);
                    }
                    if (wrong != null) wrong += " after " + string.Join(", ", did);
                }
                Check(wrong == null, "battle-words.leads: 400 battles in which anything happens in any order: it leads exactly from an answer carried out until the army goes back, and never once it is out or the battle is decided (" + (wrong ?? "each time") + ")");
            }

            // ---------- the files ----------

            private string Folder(bool make = true)
            {
                string f = Path.Combine(_root, "f" + ++_folders);
                if (make) Directory.CreateDirectory(f);
                return f;
            }

            private static readonly DateTime Now = new DateTime(2026, 12, 25, 3, 0, 0, DateTimeKind.Utc);
            private const string Battle = "20261225-040000";

            private void Room()
            {
                string f = Folder(), room = Path.Combine(f, "room.json");
                var p = new BattlePost(f, Fresh);
                Check(!p.RoomAlive(Now), "battle-safety.room-fresh: no room.json: it isn't there");
                foreach (var (age, alive) in new[] { (0.0, true), (1.0, true), (14.0, true), (16.0, false), (3600.0, false) })
                {
                    File.WriteAllText(room, "{\"at\": \"2000-01-01T00:00:00Z\", \"version\": \"1\", \"busy\": false}");
                    File.SetLastWriteTimeUtc(room, Now.AddSeconds(-age));
                    Check(p.RoomAlive(Now) == alive, "battle-safety.room-fresh: room.json was written " + age + " seconds ago: it is " + (alive ? "there" : "gone") + ", by the file's own time and not by what it says");
                }
                File.WriteAllText(room, "");
                File.SetLastWriteTimeUtc(room, Now);
                Check(p.RoomAlive(Now), "battle-safety.room-fresh: a room.json caught while it is empty is a sign of life all the same");
                using (new FileStream(room, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) Check(p.RoomAlive(Now), "battle-safety.room-fresh: and one that is locked just now too");
                File.Delete(room);
                Check(!p.RoomAlive(Now), "battle-safety.room-fresh: room.json was taken away: it is gone");
                Check(!new BattlePost(Path.Combine(f, "nowhere"), Fresh).RoomAlive(Now) && !new BattlePost("", Fresh).RoomAlive(Now) && !new BattlePost(null, Fresh).RoomAlive(Now) && !new BattlePost("a|b?*", Fresh).RoomAlive(Now), "contract: a folder that isn't there, or can't be one: nobody is there, and nothing throws");
            }

            private void NamesOfFiles()
            {
                Check(BattlePost.Name("wake", 1) == "wake-001.json" && BattlePost.Name("wake", 2) == "wake-002.json" && BattlePost.Name("answer", 47) == "answer-047.json" && BattlePost.Name("answer", 999) == "answer-999.json" && BattlePost.Name("wake", 1000) == "wake-1000.json",
                      "contract, the folder: names count up with three figures (" + BattlePost.Name("wake", 1) + ", " + BattlePost.Name("answer", 47) + ", " + BattlePost.Name("wake", 1000) + ")");
            }

            private static string[] FilesIn(string folder) => Directory.Exists(folder) ? Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Select(Path.GetFileName).OrderBy(x => x).ToArray() : new string[0];

            private void Writes()
            {
                string f = Folder(false);
                var p = new BattlePost(f, Fresh);
                const string text = "{\"n\": 1, \"realm\": \"Rhûn\", \"lord\": \"Balakhôr\"}";
                bool written = p.Write(Battle, "wake-001.json", text);
                string at = Path.Combine(f, Battle, "wake-001.json"), got = File.Exists(at) ? File.ReadAllText(at) : null;
                Check(written && got == text && FilesIn(f).SequenceEqual(new[] { "wake-001.json" }), "contract, the folder: a wake is written into its battle's folder, which is made for it, whole, with its foreign letters, and nothing else stays behind (" + written + "; " + (got ?? "no file") + "; " + string.Join(", ", FilesIn(f)) + ")");
                byte[] bytes = File.Exists(at) ? File.ReadAllBytes(at) : new byte[0];
                Check(bytes.Length > 0 && bytes[0] == (byte)'{', "contract, the folder: the file begins with the text itself, so that any program can read it");
                bool again = p.Write(Battle, "wake-001.json", "{\"n\": 1}");
                Check(again && File.ReadAllText(at) == "{\"n\": 1}" && FilesIn(f).Length == 1, "contract, the folder: written once more, the newer text stands there (" + File.ReadAllText(at) + ")");
                Check(p.Write("20261225-050000", "wake-001.json", "{}") && p.Write(Battle, "over.json", "{}") && FilesIn(f).Length == 3, "contract, the folder: another battle has a folder of its own (" + string.Join(", ", FilesIn(f)) + ")");
            }

            /// <summary>Somebody who reads all the time finds the old text or the new one, never half of one.</summary>
            private void WritesWhole()
            {
                string f = Folder();
                var p = new BattlePost(f, Fresh);
                string[] texts = { "{\"a\": \"" + new string('a', 400000) + "\"}", "{\"b\": \"" + new string('b', 700000) + "\"}" };
                p.Write(Battle, "wake-001.json", texts[0]);
                string at = Path.Combine(f, Battle, "wake-001.json"), half = null;
                int read = 0, missing = 0;
                bool stop = false;
                var reader = new Thread(() =>
                {
                    while (!Volatile.Read(ref stop) && half == null)
                    {
                        try
                        {
                            using (var s = new FileStream(at, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                            using (var r = new StreamReader(s, Encoding.UTF8)) { string t = r.ReadToEnd(); read++; if (t != texts[0] && t != texts[1]) half = t.Length + " letters"; }
                        }
                        catch (FileNotFoundException) { missing++; }
                        catch (IOException) { }
                        catch (UnauthorizedAccessException) { }
                    }
                }) { IsBackground = true };
                reader.Start();
                int kept = 0;
                for (int i = 1; i <= 150; i++) if (p.Write(Battle, "wake-001.json", texts[i % 2])) kept++;
                Volatile.Write(ref stop, true);
                reader.Join(5000);
                Check(half == null && read > 0 && kept > 0, "contract, the folder: every file is written whole under another name and then renamed: read " + read + " times while it was written " + kept + " times, never half of it (" + (half ?? "each whole") + ")");
                Check(FilesIn(f).Length == 1, "contract, the folder: and no leftovers (" + string.Join(", ", FilesIn(f).Take(5)) + ")");
            }

            private void CantWrite()
            {
                string f = Folder();
                var p = new BattlePost(f, Fresh);
                p.Write(Battle, "wake-001.json", "{\"old\": 1}");
                string at = Path.Combine(f, Battle, "wake-001.json");
                bool locked;
                using (new FileStream(at, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) locked = p.Write(Battle, "wake-001.json", "{\"new\": 1}");
                Check(FilesIn(f).SequenceEqual(new[] { "wake-001.json" }), "contract, the folder: what couldn't be written leaves nothing behind (" + string.Join(", ", FilesIn(f)) + ")");
                Check(!locked && File.ReadAllText(at) == "{\"old\": 1}", "contract: somebody holds the file: it can't be written now, which is said, and what stood there is still whole (" + locked + "; " + File.ReadAllText(at) + ")");
                Check(p.Write(Battle, "wake-001.json", "{\"new\": 1}") && File.ReadAllText(at) == "{\"new\": 1}" && FilesIn(f).Length == 1, "contract: and once it is free it can (" + string.Join(", ", FilesIn(f)) + ")");
                // a file stands where the battle's folder should be
                File.WriteAllText(Path.Combine(f, "20261225-060000"), "x");
                Check(!p.Write("20261225-060000", "wake-001.json", "{}"), "contract: a file stands where the battle's folder should be: not written, and nothing throws");
                Check(!p.Write(Battle, "a|b?.json", "{}") && !p.Write(null, null, null) && !new BattlePost(null, Fresh).Write(Battle, "wake-001.json", "{}") && !new BattlePost("a|b?*", Fresh).Write(Battle, "wake-001.json", "{}"), "contract: names and folders that can't be: not written, and nothing throws");
            }

            private static void Put(string folder, int n, string text)
            {
                Directory.CreateDirectory(Path.Combine(folder, Battle));
                File.WriteAllText(Path.Combine(folder, Battle, "answer-" + n.ToString("000") + ".json"), text);
            }

            private void Answers()
            {
                string f = Folder();
                var p = new BattlePost(f, Fresh);
                Check(p.Answer(Battle, 1, Now) == null && p.Answer("20200101-000000", 1, Now) == null && new BattlePost(null, Fresh).Answer(Battle, 1, Now) == null && p.Answer(null, 1, Now) == null, "contract, an answer: there is none yet, or no folder at all: null");
                Put(f, 2, "{\"n\": 2, \"ok\": true, \"seconds\": 21.3, \"answer\": {\"wake\": 2, \"orders\": [{\"formation\": \"infantry\", \"do\": \"stop\"}]}}");
                Check(p.Answer(Battle, 1, Now) == null, "contract, an answer: the answer to wake 2 is none to wake 1");
                BattleReply r = p.Answer(Battle, 2, Now);
                Check(r != null && r.N == 2 && r.Ok && Math.Abs(r.Seconds - 21.3) < 0.001 && r.Answer != null && r.Answer.Leads && r.Answer.Orders.Count == 1 && r.Answer.Orders[0].Formation == "infantry", "contract, an answer: what the agent wrote, and how long it took");
                Check(p.Answer(Battle, 2, Now) == null && p.Answer(Battle, 2, Now.AddSeconds(60)) == null, "battle-safety.late: it is given out once, so that no answer is carried out twice");
                Put(f, 3, "{\"n\": 3, \"ok\": false, \"why\": \"nothing came for 45 s\"}");
                BattleReply no = p.Answer(Battle, 3, Now);
                Check(no != null && no.N == 3 && !no.Ok && no.Answer == null && (no.Why ?? "").Contains("nothing came for 45 s") && p.Answer(Battle, 3, Now) == null, "contract, an answer: none came from the agent, and the reason (" + no?.Why + ")");
                Put(f, 4, "{\"n\": 4, \"ok\": true, \"answer\": {}}");
                BattleReply empty = p.Answer(Battle, 4, Now);
                Check(empty != null && empty.Ok && empty.Answer != null && !empty.Answer.Leads && empty.Answer.Faults.Count == 0, "contract, an answer: one without orders is an answer");
                foreach (string odd in new[] { "\"I hold the hill.\"", "[]", "7", "null" })
                {
                    int n = 10 + odd.Length;
                    Put(f, n, "{\"n\": " + n + ", \"ok\": true, \"answer\": " + odd + "}");
                    BattleReply o = p.Answer(Battle, n, Now);
                    Check(o != null && o.Ok && o.Answer != null && !o.Answer.Leads && o.Answer.Faults.Count >= 1, "contract, an answer: " + odd + " is no object: a fault, and nothing to do (" + (o?.Answer == null ? "none" : string.Join(" / ", o.Answer.Faults)) + ")");
                }
                Directory.CreateDirectory(Path.Combine(f, Battle));
                File.WriteAllText(Path.Combine(f, Battle, "answer-030.json"), "{\"n\": 30, \"ok\": true, \"answer\": {}}", new UTF8Encoding(true));
                Check(p.Answer(Battle, 30, Now)?.Ok == true, "contract, an answer: one that begins with the mark some programs put before their text is read too");
                Put(f, 5, "{\"n\": 5, \"ok\": true, \"answer\": {}}");
                Check(new BattlePost(f, Fresh).Answer(Battle, 5, Now) != null && p.Answer(Battle, 5, Now) != null, "contract, an answer: what one post has given out is its own affair");
            }

            private void BrokenAnswers()
            {
                foreach (string broken in new[] { "", "{\"n\": 1, \"ok\": tr", "no json at all", "[1, 2]", "\"text\"" })
                {
                    string f = Folder(), say = broken == "" ? "an empty file" : "\"" + broken + "\"";
                    var p = new BattlePost(f, Fresh);
                    Put(f, 1, broken);
                    BattleReply at0 = p.Answer(Battle, 1, Now), at2 = p.Answer(Battle, 1, Now.AddSeconds(2)), at4 = p.Answer(Battle, 1, Now.AddSeconds(4)), at5 = p.Answer(Battle, 1, Now.AddSeconds(5));
                    Check(at0 == null && at2 == null, "battle-safety.files: " + say + ": it is tried again for 3 seconds, since it may still be written (" + (at0 == null ? "" : "given at once; ") + (at2 == null ? "" : "given after 2 seconds") + ")");
                    Check(at4 != null && !at4.Ok && at4.Answer == null && at4.N == 1 && !string.IsNullOrWhiteSpace(at4.Why) && at5 == null, "contract, an answer: " + say + ": after 3 seconds it counts as one that can't be read, once (" + (at4 == null ? "nothing" : at4.Ok + ", " + at4.Why) + ")");
                }
                // whole after all
                string g = Folder();
                var q = new BattlePost(g, Fresh);
                Put(g, 1, "{\"n\": 1, \"ok\": tr");
                BattleReply first = q.Answer(Battle, 1, Now);
                Put(g, 1, "{\"n\": 1, \"ok\": true, \"answer\": {\"orders\": [{\"formation\": \"archers\", \"do\": \"stop\"}]}}");
                BattleReply then = q.Answer(Battle, 1, Now.AddSeconds(1));
                Check(first == null && then != null && then.Ok && then.Answer.Orders.Count == 1, "contract, an answer: half written at first and whole a second later: it counts");
                // the three seconds are each answer's own, and run from the first try
                Put(g, 2, "{");
                Put(g, 3, "{");
                q.Answer(Battle, 2, Now.AddSeconds(100));
                q.Answer(Battle, 3, Now.AddSeconds(102));
                Check(q.Answer(Battle, 3, Now.AddSeconds(104)) == null && q.Answer(Battle, 2, Now.AddSeconds(104)) != null && q.Answer(Battle, 3, Now.AddSeconds(106)) != null, "contract, an answer: the 3 seconds run for each answer from its own first try");
            }

            private void LockedAnswers()
            {
                string f = Folder();
                var p = new BattlePost(f, Fresh);
                Put(f, 1, "{\"n\": 1, \"ok\": true, \"answer\": {}}");
                Put(f, 2, "{\"n\": 2, \"ok\": true, \"answer\": {}}");
                BattleReply at0, at4;
                using (new FileStream(Path.Combine(f, Battle, "answer-001.json"), FileMode.Open, FileAccess.ReadWrite, FileShare.None)) at0 = p.Answer(Battle, 1, Now);
                BattleReply free = p.Answer(Battle, 1, Now.AddSeconds(1));
                Check(at0 == null && free != null && free.Ok, "battle-safety.files: a file somebody holds is tried again, and read once it is free");
                using (new FileStream(Path.Combine(f, Battle, "answer-002.json"), FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { p.Answer(Battle, 2, Now); at4 = p.Answer(Battle, 2, Now.AddSeconds(4)); }
                Check(at4 != null && !at4.Ok && p.Answer(Battle, 2, Now.AddSeconds(5)) == null, "contract, an answer: held for longer than 3 seconds it counts as one that can't be read, and isn't given out a second time once it is free (" + (at4?.Why ?? "nothing") + ")");
            }
        }

        // ---------- the settings of a battle, and which battles it joins ----------

        /// <summary>battle.txt and the kinds of battle the agent, and the trial without an agent, stay out of (contract battle-loading, BattleOptions). The way in must be shut unless I open it.</summary>
        private sealed class BattleOptionsBench
        {
            private static readonly BattleKind[] Kinds = { BattleKind.Field, BattleKind.Storm, BattleKind.Ambush, BattleKind.Hideout, BattleKind.Sea, BattleKind.LordsHall };
            private static readonly (string Name, bool Default, Func<BattleOptions, bool> Get, Action<BattleOptions, bool> Set)[] Switches =
            {
                ("battle_agent", false, o => o.Agent, (o, v) => o.Agent = v), ("battle_trial", false, o => o.Trial, (o, v) => o.Trial = v), ("battle_wait", true, o => o.Wait, (o, v) => o.Wait = v),
                ("battle_place", true, o => o.Place, (o, v) => o.Place = v), ("battle_orders", true, o => o.Orders, (o, v) => o.Orders = v), ("battle_form", true, o => o.Form, (o, v) => o.Form = v),
                ("battle_sieges", false, o => o.Sieges, (o, v) => o.Sieges = v), ("battle_engines", true, o => o.Engines, (o, v) => o.Engines = v),
                ("battle_wait_unplaced", true, o => o.WaitUnplaced, (o, v) => o.WaitUnplaced = v), ("battle_any_enemy", false, o => o.AnyEnemy, (o, v) => o.AnyEnemy = v)
            };
            private static readonly (string Name, double Default, double Other, Func<BattleOptions, double> Get, Action<BattleOptions, double> Set)[] Numbers =
            {
                ("battle_wait_seconds", 180, 95, o => o.WaitSeconds, (o, v) => o.WaitSeconds = v), ("battle_least_gap", 20, 12.5, o => o.LeastGap, (o, v) => o.LeastGap = v), ("battle_wait_least", 200, 350, o => o.WaitLeast, (o, v) => o.WaitLeast = v),
                ("battle_quiet_most", 120, 90, o => o.QuietMost, (o, v) => o.QuietMost = v), ("battle_silence", 60, 45, o => o.Silence, (o, v) => o.Silence = v),
                ("battle_lost_share", 0.25, 0.35, o => o.LostShare, (o, v) => o.LostShare = v), ("battle_room_fresh", 15, 20, o => o.RoomFresh, (o, v) => o.RoomFresh = v)
            };

            private static BattleOptions Read(params string[] lines) => BattleOptions.Read(lines);
            private static string[] Lines(BattleOptions o) => o.Written().Replace("\r\n", "\n").Split('\n');
            private static bool Fine(BattleOptions o) => string.IsNullOrWhiteSpace(o.Problem);
            /// <summary>All settings in a line, to compare two and to show them.</summary>
            private static string All(BattleOptions o) => string.Join(" ", Switches.Select(s => s.Name.Substring(7) + "=" + (s.Get(o) ? "on" : "off")).Concat(Numbers.Select(n => n.Name.Substring(7) + "=" + n.Get(o).ToString("R", CultureInfo.InvariantCulture))))
                                                                 + " room=[" + (o.Room ?? "") + "]";
            private static string Differs(BattleOptions a, BattleOptions b) => string.Join(", ", All(a).Split(' ').Zip(All(b).Split(' '), (x, y) => x == y ? null : x + " / " + y).Where(x => x != null).DefaultIfEmpty("the same"));

            public void Run()
            {
                foreach (Action part in new Action[] { AtFirst, WhichBattles, SwitchedByFile, OddWords, OddNumbers, OddLines, WrittenAndRead })
                {
                    try { part(); }
                    catch (Exception e) { Check(false, "contract, settings: Read never throws, but " + part.Method.Name + " ended with " + e.GetType().Name + ": " + e.Message + " " + (e.StackTrace ?? "").Split('\n').FirstOrDefault()?.Trim()); }
                }
            }

            private void AtFirst()
            {
                foreach (var (what, o) in new[] { ("a new one", new BattleOptions()), ("one read from an empty file", Read()), ("one read from no lines at all", BattleOptions.Read(null)), ("one read from blank lines", Read("", "   ", "\t")) })
                {
                    string[] wrong = Switches.Where(s => s.Get(o) != s.Default).Select(s => s.Name).Concat(Numbers.Where(n => n.Get(o) != n.Default).Select(n => n.Name)).ToArray();
                    Check(wrong.Length == 0 && string.IsNullOrEmpty(o.Room) && Fine(o), "contract, settings: " + what + " has every setting as at first: agent, trial, sieges, wait_unplaced and any_enemy off, the rest on (wrong: " + (wrong.Length == 0 ? "none" : string.Join(", ", wrong)) + "; " + o.Problem + ")");
                    Check(Kinds.All(k => !string.IsNullOrWhiteSpace(o.StaysOut(k))), "battle-safety.off: " + what + " joins no battle of any kind (joins: " + string.Join(", ", Kinds.Where(k => o.StaysOut(k) == null)) + ")");
                }
            }

            /// <summary>Every kind of battle against every switch that could open the way in.</summary>
            private void WhichBattles()
            {
                foreach (bool agent in new[] { false, true })
                    foreach (bool sieges in new[] { false, true })
                        foreach (bool trial in new[] { false, true })
                            foreach (bool rest in new[] { false, true })   // all the other switches together
                            {
                                var o = new BattleOptions { Agent = agent, Sieges = sieges, Trial = trial, Wait = rest, Place = rest, Orders = rest, Form = rest, Engines = rest, WaitUnplaced = rest, AnyEnemy = rest };
                                string set = "agent " + (agent ? "on" : "off") + ", sieges " + (sieges ? "on" : "off") + ", trial " + (trial ? "on" : "off") + ", the rest " + (rest ? "on" : "off");
                                foreach (BattleKind k in Kinds)
                                {
                                    bool may = agent && (k == BattleKind.Field || k == BattleKind.Storm && sieges);
                                    string why = o.StaysOut(k);
                                    Check(may ? why == null : !string.IsNullOrWhiteSpace(why), (k == BattleKind.Storm ? "battle-siege.off-at-first" : !agent ? "battle-safety.off" : "contract, which battles") + ": " + set + ": " + (k == BattleKind.Field ? "a field battle" : k == BattleKind.Storm ? "a storm"
                                          : k == BattleKind.Ambush ? "an ambush out of a besieged place" : k == BattleKind.Hideout ? "a hideout" : k == BattleKind.Sea ? "a battle at sea" : "the lords' hall") + (may ? " it may join" : " it stays out of, and says why") + " (" + (why ?? "may join") + ")");
                                }
                                Check(!string.IsNullOrWhiteSpace(o.StaysOut((BattleKind)99)) && !string.IsNullOrWhiteSpace(o.StaysOut((BattleKind)(-1))), "contract, which battles: a kind nobody has heard of it stays out of (" + set + ")");
                            }
                var on = new BattleOptions { Agent = true };
                string first = on.StaysOut(BattleKind.Storm);
                on.Sieges = true;
                bool then = on.StaysOut(BattleKind.Storm) == null;
                on.Sieges = false;
                Check(first != null && then && on.StaysOut(BattleKind.Storm) != null, "battle-siege.off-at-first: the answer goes by the switches as they stand when it is asked");
            }

            private void SwitchedByFile()
            {
                BattleOptions trial = Read("battle_agent = on", "battle_trial = on"), field = Read("battle_agent = on"), storms = Read("battle_agent = on", "battle_sieges = on"), noAgent = Read("battle_trial = on", "battle_sieges = on", "battle_any_enemy = on");
                Check(trial.Agent && trial.Trial && !trial.Sieges && trial.StaysOut(BattleKind.Field) == null && Kinds.Where(k => k != BattleKind.Field).All(k => trial.StaysOut(k) != null), "battle-siege.off-at-first: a file that turns on the agent and the trial: into field battles and nothing else (" + All(trial) + ")");
                Check(field.StaysOut(BattleKind.Field) == null && field.StaysOut(BattleKind.Storm) != null, "battle-siege.off-at-first: a file that turns on the agent alone: no storm (" + All(field) + ")");
                Check(storms.StaysOut(BattleKind.Storm) == null && storms.StaysOut(BattleKind.Ambush) != null && storms.StaysOut(BattleKind.LordsHall) != null, "contract, which battles: with sieges on it may storm, but no ambush and no lords' hall (" + All(storms) + ")");
                Check(Kinds.All(k => noAgent.StaysOut(k) != null), "battle-safety.off: a file that turns on the trial, sieges and any enemy, but not the agent: into nothing (" + All(noAgent) + ")");
                foreach (var s in Switches)
                {
                    BattleOptions o = Read(s.Name + " = " + (s.Default ? "off" : "on"));
                    Check(s.Get(o) != s.Default && Fine(o) && All(o).Split(' ').Zip(All(new BattleOptions()).Split(' '), (x, y) => x != y).Count(d => d) == 1, "contract, settings: " + s.Name + " turned " + (s.Default ? "off" : "on") + " changes that and nothing else (" + Differs(o, new BattleOptions()) + "; " + o.Problem + ")");
                    BattleOptions same = Read(s.Name + " = " + (s.Default ? "on" : "off"));
                    Check(Fine(same) && All(same) == All(new BattleOptions()), "contract, settings: " + s.Name + " said as it is at first changes nothing (" + Differs(same, new BattleOptions()) + "; " + same.Problem + ")");
                }
                foreach (var n in Numbers)
                {
                    BattleOptions o = Read(n.Name + " = " + n.Other.ToString(CultureInfo.InvariantCulture));
                    Check(n.Get(o) == n.Other && Fine(o) && All(o).Split(' ').Zip(All(new BattleOptions()).Split(' '), (x, y) => x != y).Count(d => d) == 1, "contract, settings: " + n.Name + " set to " + n.Other.ToString(CultureInfo.InvariantCulture) + " changes that and nothing else (" + Differs(o, new BattleOptions()) + "; " + o.Problem + ")");
                }
            }

            /// <summary>A word written otherwise, and one that is no word: never on by mistake.</summary>
            private void OddWords()
            {
                CultureInfo was = CultureInfo.CurrentCulture;
                foreach (string culture in new[] { "en-US", "tr-TR", "de-DE" })
                    try
                    {
                        CultureInfo.CurrentCulture = new CultureInfo(culture);
                        foreach (string off in new[] { "off", "off ", "OFF", "Off", "\toff\t", "oFF" })
                            foreach (string line in new[] { "battle_sieges = " + off, "battle_sieges=" + off, "  battle_sieges   =   " + off, "Battle_Sieges = " + off, "BATTLE_SIEGES = " + off })
                            {
                                BattleOptions o = Read("battle_agent = on", line, "battle_wait = " + off);
                                if (!o.Sieges && !o.Wait && o.Agent && Fine(o) && o.StaysOut(BattleKind.Storm) != null) continue;
                                Check(false, "contract, settings: [" + line.Replace("\t", "<tab>") + "] is off, " + culture + " (" + All(o) + "; " + o.Problem + ")");
                            }
                        foreach (string on in new[] { "on", "on ", "ON", "On", "\ton" })
                            foreach (string line in new[] { "battle_sieges = " + on, "battle_sieges=" + on, "BATTLE_SIEGES = " + on })
                            {
                                BattleOptions o = Read("battle_agent = on", line);
                                if (o.Sieges && Fine(o) && o.StaysOut(BattleKind.Storm) == null) continue;
                                Check(false, "contract, settings: [" + line.Replace("\t", "<tab>") + "] is on, " + culture + " (" + All(o) + "; " + o.Problem + ")");
                            }
                        Check(true, "contract, settings: on and off in capitals, with spaces round them, with none, and names in capitals are read as what they say, " + culture);
                    }
                    finally { CultureInfo.CurrentCulture = was; }

                foreach (string word in new[] { "of", "offf", "onn", "o n", "", "maybe", "not on", "on?", "off on", "on off", "=", "= on", "2", "-1", "nope", "none", "\u043en", "on" + "\u200b" })
                    foreach (string name in new[] { "battle_agent", "battle_sieges", "battle_trial" })
                    {
                        BattleOptions o = Read(name + " = " + word);
                        bool on = Switches.First(s => s.Name == name).Get(o);
                        if (!on && !Fine(o) && o.Problem.Contains(name)) continue;
                        Check(false, "contract, settings: " + name + " = [" + word + "] isn't understood: it stays off, and Problem names it (" + (on ? "ON" : "off") + "; " + (o.Problem ?? "no problem") + ")");
                    }
                Check(true, "contract, settings: words that are neither on nor off never turn on the agent, sieges or the trial, and are named");
                BattleOptions wait = Read("battle_wait = of", "battle_sieges = off", "battle_agent = on");
                Check(wait.Wait && wait.Agent && !wait.Sieges && (wait.Problem ?? "").Contains("battle_wait"), "contract, settings: one that is on at first and isn't understood stays on, is named, and the lines after it count (" + All(wait) + "; " + wait.Problem + ")");
                // words people use for on and off: understood or named, but never the wrong way round
                foreach (string word in new[] { "false", "no", "0", "False" }) { BattleOptions o = Read("battle_agent = " + word); Check(!o.Agent, "contract, settings: battle_agent = " + word + " doesn't turn it on (" + (o.Problem ?? "no problem") + ")"); }
                foreach (string word in new[] { "true", "yes", "1" }) { BattleOptions o = Read("battle_agent = " + word); Check(o.Agent || !Fine(o), "contract, settings: battle_agent = " + word + " turns it on or is named, but isn't passed over in silence (" + (o.Agent ? "on" : "off") + "; " + (o.Problem ?? "no problem") + ")"); }
            }

            private void OddNumbers()
            {
                foreach (var n in Numbers)
                    foreach (string word in new[] { "", "abc", "NaN", "-5", "Infinity", "-Infinity", "1e400", "12 3", "ten" })
                    {
                        BattleOptions o = Read(n.Name + " = " + word, "battle_agent = on");
                        double v = n.Get(o);
                        if (v == n.Default && !Fine(o) && o.Problem.Contains(n.Name) && o.Agent) continue;
                        // one it understands but that is beyond its limits may be brought inside them
                        if (word == "-5" && v >= 0 && !double.IsInfinity(v) && o.Agent) continue;
                        Check(false, "contract, settings: " + n.Name + " = [" + word + "] isn't understood: it stays as at first, is named, and the lines after it count (" + v.ToString(CultureInfo.InvariantCulture) + "; " + (o.Problem ?? "no problem") + ")");
                    }
                Check(true, "contract, settings: numbers that are none, endless or below zero never get in");
                foreach (string far in new[] { "1000", "9", "0", "301" })
                {
                    double v = Read("battle_wait_seconds = " + far).WaitSeconds;
                    Check(v >= 10 && v <= 300, "battle-loading: battle_wait_seconds = " + far + " is outside 10 to 300: the loading is never held for longer or shorter than that (" + v.ToString(CultureInfo.InvariantCulture) + ")");
                }
                foreach (double edge in new[] { 10.0, 300 }) { double v = Read("battle_wait_seconds = " + edge.ToString(CultureInfo.InvariantCulture)).WaitSeconds; Check(v == edge, "battle-loading: battle_wait_seconds = " + edge + " is still allowed (" + v + ")"); }
                foreach (string share in new[] { "1.5", "7" }) { double v = Read("battle_lost_share = " + share).LostShare; Check(v >= 0 && v <= 1, "contract, settings: battle_lost_share = " + share + " is more than all of them, and isn't taken as it is (" + v.ToString(CultureInfo.InvariantCulture) + ")"); }
                CultureInfo was = CultureInfo.CurrentCulture;
                try
                {
                    CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
                    BattleOptions o = Read("battle_lost_share = 0.35", "battle_least_gap = 12.5");
                    Check(o.LostShare == 0.35 && o.LeastGap == 12.5 && Fine(o), "contract, settings: 0.35 and 12.5 are read the same on a Turkish computer, where a comma stands for the point (" + All(o) + ")");
                }
                finally { CultureInfo.CurrentCulture = was; }
            }

            private void OddLines()
            {
                foreach (string line in new[] { "# battle_agent = on", "#battle_agent = on", "   # battle_agent = on", "// battle_agent = on", "battle_agent = off # on later", "battle_agent", "battle_agents = on", "battle agent = on", "agent = on", "xbattle_agent = on", "= on", "on" })
                {
                    BattleOptions o = Read(line);
                    Check(!o.Agent && Kinds.All(k => o.StaysOut(k) != null), "contract, settings: the line [" + line + "] doesn't turn the agent on (" + (o.Agent ? "ON" : "off") + "; " + (o.Problem ?? "no problem") + ")");
                }
                foreach (string line in new[] { "battle_seiges = on", "battle_storm = on", "battle_agents = on" })
                {
                    BattleOptions o = Read("battle_agent = on", line);
                    Check(o.Agent && !o.Sieges && !Fine(o) && o.Problem.Contains(line.Split(' ')[0]), "contract, settings: a setting nobody knows, " + line.Split(' ')[0] + ", is named, and nothing is turned on by it (" + Differs(o, Read("battle_agent = on")) + "; " + (o.Problem ?? "no problem") + ")");
                }
                BattleOptions odd = Read(null, "\uFEFFbattle_agent = on", "", "%&/()=", "battle_sieges = off", null, "\0\0", "battle_trial = on");
                Check(odd.Trial && !odd.Sieges, "contract, settings: missing and broken lines among good ones take none of the good ones with them (" + All(odd) + "; " + odd.Problem + ")");
                BattleOptions bom = Read("\uFEFFbattle_agent = off", "battle_sieges = off"), bomOn = Read("\uFEFFbattle_agent = on");
                Check(!bom.Agent && (bomOn.Agent || !Fine(bomOn)), "contract, settings: a mark at the file's beginning, as some editors leave it, doesn't turn a line round, nor is it passed over in silence (" + (bomOn.Agent ? "on" : "off") + "; " + (bomOn.Problem ?? "no problem") + ")");
                BattleOptions twice = Read("battle_agent = on", "battle_sieges = on", "battle_agent = off", "battle_sieges = off");
                Check(!twice.Agent && !twice.Sieges, "contract, settings: turned on and further down off again: off (" + All(twice) + ")");
            }

            /// <summary>What Written writes, Read reads back as it is: every setting by itself, and all of them otherwise at once.</summary>
            private void WrittenAndRead()
            {
                CultureInfo was = CultureInfo.CurrentCulture;
                foreach (string culture in new[] { "en-US", "tr-TR", "ar-SA", "sv-SE" })
                    try
                    {
                        CultureInfo.CurrentCulture = new CultureInfo(culture);
                        BattleOptions plain = new BattleOptions(), back = BattleOptions.Read(Lines(plain));
                        Check(All(back) == All(plain) && Fine(back), "contract, settings: the file as first written is read back without a problem, " + culture + " (" + Differs(back, plain) + "; " + back.Problem + ")");
                        var changed = new List<KeyValuePair<string, BattleOptions>>();
                        foreach (var s in Switches) { var o = new BattleOptions(); s.Set(o, !s.Default); changed.Add(new KeyValuePair<string, BattleOptions>(s.Name, o)); }
                        foreach (var n in Numbers) { var o = new BattleOptions(); n.Set(o, n.Other); changed.Add(new KeyValuePair<string, BattleOptions>(n.Name, o)); }
                        foreach (string room in new[] { @"C:\Program Files\Battle Room\BattleRoom.exe", "D:\\Rh\u00fbn \u00e7\u0131\u011f\\a=b #1\\BattleRoom.exe" }) changed.Add(new KeyValuePair<string, BattleOptions>("battle_room", new BattleOptions { Room = room }));
                        var all = new BattleOptions { Room = @"C:\x\BattleRoom.exe" };
                        foreach (var s in Switches) s.Set(all, !s.Default);
                        foreach (var n in Numbers) n.Set(all, n.Other);
                        changed.Add(new KeyValuePair<string, BattleOptions>("everything at once", all));
                        foreach (KeyValuePair<string, BattleOptions> c in changed)
                        {
                            back = BattleOptions.Read(Lines(c.Value));
                            Check(All(back) == All(c.Value) && Fine(back), "contract, settings: " + c.Key + " changed, written and read back, is as it was, and so is the rest, " + culture + " (" + Differs(back, c.Value) + "; " + back.Problem + ")");
                        }
                    }
                    finally { CultureInfo.CurrentCulture = was; }

                // the whole file: every setting has its line, on which I can change it by hand
                string[] file = Lines(new BattleOptions());
                foreach (var s in Switches)
                {
                    int[] at = Enumerable.Range(0, file.Length).Where(i => file[i].TrimStart().StartsWith(s.Name, StringComparison.Ordinal) && !file[i].TrimStart().Substring(s.Name.Length).StartsWith("_", StringComparison.Ordinal)).ToArray();
                    string[] mine = file.ToArray();
                    if (at.Length == 1) mine[at[0]] = s.Name + " = " + (s.Default ? "off" : "on");
                    BattleOptions o = BattleOptions.Read(mine);
                    Check(at.Length == 1 && s.Get(o) != s.Default && Fine(o), "contract, settings: the file written has one line for " + s.Name + ", and changed there by hand it counts (" + at.Length + " lines; " + Differs(o, new BattleOptions()) + "; " + o.Problem + ")");
                }
                string whole = new BattleOptions().Written();
                string[] missing = Switches.Select(s => s.Name).Concat(Numbers.Select(n => n.Name)).Concat(new[] { "battle_room" }).Where(n => !file.Any(l => l.TrimStart().StartsWith(n, StringComparison.Ordinal))).ToArray();
                Check(missing.Length == 0, "contract, settings: the file holds every setting (missing: " + (missing.Length == 0 ? "none" : string.Join(", ", missing)) + ")");
                Check(Kinds.All(k => BattleOptions.Read(Lines(new BattleOptions())).StaysOut(k) != null), "battle-safety.off: the file as first written lets it into no battle");
            }
        }
    }
}
