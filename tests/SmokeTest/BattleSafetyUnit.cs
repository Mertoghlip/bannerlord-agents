using System;
using System.Collections.Generic;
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
        /// how long the loading picture may wait, and the files. Written from the entries and the contract alone; each check begins with the id of the entry it tests.
        /// </summary>
        private static void BattleSafetyUnitTests(string root) => new BattleSafetyBench(Path.Combine(root, "battle_safety")).Run();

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
    }
}
