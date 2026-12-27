using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BannerlordAgents.Battle;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// The unit my-side-in-sieges, as far as it needs no game (ontology/contracts/battle-my-sieges.md, section 6): I am told once when men sent somewhere have arrived, with how many and how many fell on the way, and once
        /// when they can't get there. Written from the entries and the contract alone; each check begins with the id of the entry it tests, or with "contract".
        /// </summary>
        private static void BattleMineSiegeUnitTests()
        {
            CultureInfo was = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("de-DE");
                var bench = new BattleMineSiegeBench();
                foreach (Action part in new Action[] { bench.Arrive, bench.HowMany, bench.NoRoom, bench.OnceForAnOrder, bench.FewWhoStay, bench.Stuck, bench.AfterAll, bench.AfterAllStorm, bench.AfterAllLine, bench.NotStuck, bench.NoWay, bench.StormsAreWon, bench.OverAndDone, bench.Several, bench.NotKnown, bench.StepByStep, bench.EveryPlace, bench.OrderedOnce, bench.EnginesRead, bench.LongSieges })
                {
                    try { part(); }
                    catch (Exception e) { Check(false, "contract: " + part.Method.Name + " ran to its end without an exception (" + e.GetType().Name + ": " + e.Message + " " + (e.StackTrace ?? "").Split('\n').FirstOrDefault()?.Trim() + ")"); }
                }
            }
            finally { CultureInfo.CurrentCulture = was; }
        }

        private sealed class BattleMineSiegeBench
        {
            private const string Wall = "the left wall";
            private static readonly double[] There = { 100, -80 };

            private static string Lines(IEnumerable<MyTold> t) => t == null || !t.Any() ? "nothing" : string.Join(" / ", t.Select(x => x.Kind + ": " + x.Text));

            /// <summary>One formation on its way, looked at twice a second.</summary>
            private sealed class Way
            {
                public readonly BattleArrivals A = new BattleArrivals();
                public readonly List<(double T, MyTold What)> Told = new List<(double, MyTold)>();
                public double T, Ahead, Pace = 2;
                public int Men = 100, Fallen, At;                       // At: how many stand at the place
                public bool Fights, Busy, Storms, Known = true;
                public int? Room;                                       // for how many the place has ground
                public int? Up;                                         // of a storm: who stands at the side's place, whatever step they are on
                public readonly string Name;
                public Way(string name = "infantry") { Name = name; }
                private readonly BattleGathering _comes = new BattleGathering();   // whether more still come: one count for both agents
                private bool? _nobody;

                public BattleFormation Me() => new BattleFormation { Name = Name, Kind = "infantry", Men = Men, Had = Men + Fallen, Fallen = Fallen, Fled = 0, At = new[] { Ahead, -80.0 }, Map = new[] { Ahead, 80.0 }, Facing = new[] { 1.0, 0 }, Heading = new[] { 1.0, 0 }, Width = 20, Depth = 6, Speed = Pace, Contact = Fights ? new List<string> { "their infantry" } : new List<string>(), There = Known ? At : (int?)null, Room = Room,
                    // the battle agent's own measure: seven in ten of them, or of as many as have ground there
                    Arrived = Known ? At >= 0.7 * Math.Min(Men, Room ?? Men) - 1e-9 : (bool?)null, NoMore = _nobody };
                public BattleMoment Now() => new BattleMoment { T = T, Own = new List<BattleFormation> { Me() }, Theirs = new List<BattleFormation>() };
                public Way Sent(string key = "1", string place = Wall) { A.Sent(Name, key, place, There, Now()); return this; }
                public Way Go(double seconds, Action<Way> script = null)
                {
                    for (double end = T + seconds; T < end - 0.01; )
                    {
                        T += 0.5;
                        Ahead = Math.Min(100, Ahead + Pace * 0.5);
                        script?.Invoke(this);
                        _nobody = Known ? _comes.NoMore(There, At, Men, Room, T) : (bool?)null;
                        foreach (MyTold t in A.Look(Now(), f => Busy, f => Storms, null, f => Up) ?? new List<MyTold>()) Told.Add((T, t));
                    }
                    return this;
                }
                public string Said => Told.Count == 0 ? "nothing told" : string.Join(" / ", Told.Select(t => t.T.ToString("0.#", CultureInfo.InvariantCulture) + " s " + t.What.Kind + ": " + t.What.Text));
            }

            public void Arrive()
            {
                Way w = new Way { Ahead = 40 }.Sent().Go(20);
                bool quiet = w.Told.Count == 0;
                w.At = 69; w.Go(3);
                bool most = w.Told.Count == 0;
                w.At = 70; double t = w.T; w.Go(3);
                Check(quiet && most && w.Told.Count == 1 && w.Told[0].What.Kind == "arrived" && w.Told[0].T <= t + 0.5 && w.Told[0].What.Formation == "infantry" && w.Told[0].What.Text == "infantry: at " + Wall + ", 70 of 100 men, nobody fell on the way.", "battle-my-sieges.told-of-orders: on the way nothing is told, nor with 69 of a hundred there; with 70 they have arrived, and the number that stands there is told (" + w.Said + ")");
                w = new Way { Ahead = 40 }.Sent();
                w.At = 100; w.Go(2);
                Check(w.Told.Count == 1 && w.Told[0].What.Text == "infantry: at " + Wall + ", 100 men, nobody fell on the way.", "contract, what is told: \"100 men\" only when all hundred stand there (" + w.Said + ")");
            }

            public void HowMany()
            {
                Way w = new Way { Ahead = 40, Men = 96, Fallen = 30 }.Sent().Go(5);
                w.Men = 82; w.Fallen = 44; w.Go(5);
                w.At = 82; w.Go(2);
                Check(w.Told.Count == 1 && w.Told[0].What.Text == "infantry: at " + Wall + ", 82 men, 14 fell on the way.", "battle-my-sieges.told-of-orders: 82 men there, and 14 fell on the way, counted from when the order was given, not the 30 before (" + w.Said + ")");
            }

            public void NoRoom()
            {
                Way w = new Way { Ahead = 40, Men = 168, Room = 22 }.Sent().Go(10);
                w.At = 15; w.Go(2);
                bool early = w.Told.Count > 0;
                w.At = 20; w.Go(2);
                Check(!early && w.Told.Count == 1 && w.Told[0].What.Kind == "arrived" && w.Told[0].What.Text.StartsWith("infantry: at " + Wall + ", 20 of 168 men, there is no ground for more"), "battle-my-sieges.told-of-orders: the stretch has ground for 22: with 20 of 168 up there they have arrived, and I read that there is no ground for more (" + w.Said + ")");
                w = new Way { Ahead = 40, Men = 100, Room = 500 }.Sent();
                w.At = 80; w.Go(2);
                Check(w.Told.Count == 1 && !w.Told[0].What.Text.Contains("ground"), "contract, what is told: with ground for all nothing is said of it (" + w.Said + ")");
            }

            public void OnceForAnOrder()
            {
                Way w = new Way { Ahead = 40, At = 100 }.Sent().Go(60);
                w.At = 30; w.Go(20); w.At = 100; w.Go(60);
                Check(w.Told.Count == 1, "contract, what is told: once for each order, also when they are pushed off and come back (" + w.Said + ")");
                w.Sent("1").Go(30);
                Check(w.Told.Count == 1, "contract, what is told: the same order given again is no new one (" + w.Said + ")");
                w.At = 0; w.Ahead = 40; w.Sent("2").Go(10); w.At = 100; w.Go(2);
                Check(w.Told.Count == 2, "contract, what is told: a new order is told of anew (" + w.Said + ")");
            }

            /// <summary>Some found their way up, and nobody more comes: that is a thing of its own, not an arrival.</summary>
            public void FewWhoStay()
            {
                foreach (var (men, there, told) in new[] { (100, 5, true), (100, 4, false), (100, 34, true), (100, 69, true) })
                {
                    Way w = new Way { Ahead = 98, Men = men, Pace = 0, Fights = true }.Sent().Go(2);   // in a fight, so that nobody calls them stuck
                    w.At = there; w.Go(9);
                    bool early = w.Told.Count > 0;
                    w.Go(4);
                    Check(!early && w.Told.Count == (told ? 1 : 0) && (!told || w.Told[0].What.Kind == "partly" && w.Told[0].What.Text == "infantry: only " + there + " of " + men + " men got to " + Wall + ", nobody more comes, nobody fell on the way."), "contract, what is told: " + there + " of " + men + " stand there and for ten seconds nobody more has come: " + (told ? "told as such, and not as arrived" : "too few to say so") + " (" + (early ? "too early; " : "") + w.Said + ")");
                    if (!told) continue;
                    w.Go(60);
                    bool once = w.Told.Count == 1;
                    w.At = 80; w.Go(3);
                    Check(once && w.Told.Count == 2 && w.Told[1].What.Kind == "arrived", "contract, what is told: once; and when the rest does come after all, they have arrived (" + w.Said + ")");
                }
                Way more = new Way { Ahead = 98, Men = 100, Fights = true }.Sent();
                more.Go(30, x => x.At = Math.Min(69, (int)(x.T * 2)));   // one more each half second: they are still coming
                Check(more.Told.Count == 0, "contract, what is told: as long as more come nobody says that nobody more comes (" + more.Said + ")");
            }

            public void Stuck()
            {
                Way w = new Way { Ahead = 40 }.Sent().Go(10);
                w.Pace = 0; double t = w.T;
                w.Go(38);
                bool early = w.Told.Count > 0;
                w.Go(6);
                Check(!early && w.Told.Count == 1 && w.Told[0].What.Kind == "stuck" && w.Told[0].T >= t + 38 && w.Told[0].T <= t + 42.5 && w.Told[0].What.Text.Contains("infantry can't get to " + Wall) && w.Told[0].What.Text.Contains("100 men"), "battle-my-sieges.stuck-after: they get no nearer for forty seconds and fight nobody: they are stuck (" + (early ? "too early; " : "") + w.Said + ")");
                w.Go(200);
                Check(w.Told.Count == 1, "contract, what is told: once, however long they stand there (" + w.Said + ")");
                // crawling: a metre in half a minute is no getting nearer
                w = new Way { Ahead = 40, Pace = 0.03 }.Sent().Go(60);
                Check(w.Told.Count == 1 && w.Told[0].What.Kind == "stuck", "battle-my-sieges.stuck-after: two metres in a minute is standing still, too (" + w.Said + ")");
            }

            private Way Caught(int men = 100, int fallen = 0, int? room = null)
            {
                var w = new Way { Ahead = 40, Men = men, Pace = 0, Room = room };
                w.Sent().Go(5);
                w.Men -= fallen; w.Fallen += fallen;
                return w.Go(45);
            }

            /// <summary>I was told that they can't get there, and they do after all: once more, with how many.</summary>
            public void AfterAll()
            {
                Way w = Caught();
                bool stuck = w.Told.Count == 1 && w.Told[0].What.Kind == "stuck";
                w.At = 100; w.Go(3);
                Check(stuck && w.Told.Count == 2 && w.Told[1].What.Kind == "after all" && w.Told[1].What.Formation == "infantry" && w.Told[1].What.Text == "infantry: 100 men got to " + Wall + " after all, nobody fell on the way.", "battle-my-sieges.after-all: all hundred get there after all (" + w.Said + ")");
                w.At = 0; w.Go(60); w.At = 100; w.Go(300);
                Check(w.Told.Count == 2, "battle-my-sieges.after-all: once, also when they are pushed off and come back (" + w.Said + ")");
                w.Ahead = 40; w.Pace = 2; w.At = 0; w.Sent("2").Go(5); w.At = 90; w.Go(3);
                Check(w.Told.Count == 3 && w.Told[2].What.Kind == "arrived", "contract, what is told: a new order begins anew: they have arrived, not after all (" + w.Said + ")");

                w = Caught(122, 22);
                w.At = 34; w.Go(9);
                bool early = w.Told.Count > 1;
                w.Go(4);
                Check(!early && w.Told.Count == 2 && w.Told[1].What.Kind == "after all" && w.Told[1].What.Text == "infantry: 34 of 100 men got to " + Wall + " after all, 22 fell on the way.", "battle-my-sieges.after-all: thirty-four get up, and for ten seconds nobody more has come (" + (early ? "too early; " : "") + w.Said + ")");
                w.At = 100; w.Go(60);
                Check(w.Told.Count == 2, "contract, what is told: after it nothing more, also when the rest follow (" + w.Said + ")");
                MyTold more = w.A.Won("infantry", w.Now()) ?? w.A.NoWay("infantry", "the ladder is destroyed", w.Now());
                Check(more == null, "contract, what is told: after it nothing more for men who only marched: no win and no lost way, those belong to a storm (" + (more?.Text ?? "nothing") + ")");

                foreach (var (there, told) in new[] { (4, false), (5, true) })
                {
                    w = Caught();
                    w.At = there; w.Go(120);
                    Check(w.Told.Count == (told ? 2 : 1), "contract, what is told: " + there + " get there after all: " + (told ? "told" : "too few to be told of") + " (" + w.Said + ")");
                }
                w = Caught();
                w.Go(30, x => x.At = Math.Min(69, (int)((x.T - 50) * 2)));   // one more each half second
                Check(w.Told.Count == 1, "contract, what is told: as long as more come it waits with it (" + w.Said + ")");
                w = Caught(168, 0, 22);
                w.At = 20; w.Go(3);
                Check(w.Told.Count == 2 && w.Told[1].What.Kind == "after all" && w.Told[1].What.Text.Contains("20 of 168 men") && w.Told[1].What.Text.Contains("after all") && w.Told[1].What.Text.Contains("there is no ground for more"), "battle-my-sieges.after-all: the place has ground for 22, and 20 of 168 are up there: they are there, and it is told with how many, and that there is no ground for more (" + w.Said + ")");

                foreach (bool all in new[] { false, true })
                {
                    w = Caught();
                    if (all) w.A.Clear(); else w.A.Over("infantry");
                    w.At = 100; w.Go(30);
                    Check(w.Told.Count == 1, "contract, what is told: " + (all ? "stopped" : "I took them back") + " meanwhile: nothing more is told of that order (" + w.Said + ")");
                }
                // first a few got there, then none, and after all some
                w = new Way { Ahead = 98, Pace = 0, Fights = true };
                w.Sent().Go(2); w.At = 20; w.Go(15); w.At = 0; w.Fights = false; w.Go(60);
                string kinds = string.Join(", ", w.Told.Select(t => t.What.Kind));
                w.At = 80; w.Go(15);
                Check(kinds == "partly, stuck" && w.Told.Count == 3 && w.Told[2].What.Kind == "after all", "battle-my-sieges.after-all: twenty were there, were thrown off, stuck, and eighty come after all (" + w.Said + ")");

                // why no way is left any more is news only when they had got there after all
                w = Caught();
                Check(w.A.NoWay("infantry", "the ladder is destroyed", w.Now()) == null, "contract, what is told: stuck already: that the ladder is destroyed as well isn't told");
                // the entry speaks of men of whom I was told that they can't get there, whatever the reason was
                w = new Way { Ahead = 40 }.Sent().Go(10);
                MyTold no = w.A.NoWay("infantry", "the ladder is destroyed", w.Now());
                w.At = 100; w.Go(5);
                Check(no != null && w.Told.Count == 1 && w.Told[0].What.Kind == "after all", "battle-my-sieges.after-all: I was told that no way leads there any more, and they get there after all (" + no?.Text + "; " + w.Said + ")");
                w.At = 0; w.Go(30); w.At = 100; w.Go(60);
                Check(w.Told.Count == 1, "battle-my-sieges.after-all: and that once (" + w.Said + ")");
                foreach (bool all in new[] { false, true })
                {
                    w = new Way { Ahead = 40 }.Sent().Go(10);
                    w.A.NoWay("infantry", "the ladder is destroyed", w.Now());
                    if (all) w.A.Clear(); else w.A.Over("infantry");
                    w.At = 100; w.Go(30);
                    Check(w.Told.Count == 0, "contract, what is told: no way was left, and then " + (all ? "everything was stopped" : "they were ordered anew") + ": nothing more is told of the old order (" + w.Said + ")");
                }
                // only the place of which I was told counts
                w = Caught();
                w.Sent("1", "behind the left wall"); w.At = 100; w.Go(60);
                bool quiet = w.Told.Count == 1;
                w.At = 0; w.Sent("1"); w.Go(1); w.At = 100; w.Go(5);
                Check(quiet && w.Told.Count == 2 && w.Told[1].What.Kind == "after all" && w.Told[1].What.Text.Contains(Wall), "contract, what is told: stuck on the way to the wall, and then they stand behind it again, as men do who hold a side: that is no getting there; on the wall it is (" + (quiet ? "" : "told behind it already; ") + w.Said + ")");
                // a place beside a formation that has gone on since
                foreach (bool gone in new[] { false, true })
                {
                    var a = new BattleArrivals(); var said = new List<MyTold>(); var i = new Way { Ahead = 40, Pace = 0 };
                    BattleMoment M(double t, int there, double ahead) { i.At = there; BattleMoment m = i.Now(); m.T = t; m.Own.Add(new BattleFormation { Name = "archers 2", Men = 60, Had = 60, At = new[] { ahead, -70.0 }, Map = new[] { ahead, 70.0 }, Facing = new[] { 1.0, 0 }, Fallen = 0, Fled = 0 }); return m; }
                    a.Sent("infantry", "1", BattleArrivals.Called(new BattleSpot { Of = "archers 2", Where = "behind", By = 10 }), There, M(0, 0, 50), "archers 2");
                    for (double t = 0.5; t <= 45; t += 0.5) said.AddRange(a.Look(M(t, 0, gone ? 75 : 50)) ?? new List<MyTold>());
                    for (double t = 45.5; t <= 48; t += 0.5) said.AddRange(a.Look(M(t, 100, gone ? 75 : 50)) ?? new List<MyTold>());
                    Check(said.Count == 2 && said[0].Kind == "stuck" && said[1].Kind == "after all" && said.All(x => x.Text.Contains("archers 2 has gone on since") == gone), "contract, what is told: stuck and after all, beside archers 2, who " + (gone ? "have gone on since: both lines say so" : "stand where they stood: neither line says anything of them") + " (" + Lines(said) + ")");
                }
            }

            /// <summary>For a storm it goes by who stands at the side's place, whatever step they are on, and that it is won is told besides.</summary>
            public void AfterAllStorm()
            {
                Way S() { var x = new Way { Ahead = 40, Pace = 0, Storms = true, Up = 0 }; x.Sent().Go(50); return x; }
                Way w = S();
                bool stuck = w.Told.Count == 1 && w.Told[0].What.Kind == "stuck";
                w.Up = 34; w.Go(9);
                bool early = w.Told.Count > 1;
                w.Go(4);
                Check(stuck && !early && w.Told.Count == 2 && w.Told[1].What.Kind == "after all" && w.Told[1].What.Text == "infantry: 34 of 100 men got to " + Wall + " after all, nobody fell on the way.", "battle-my-sieges.after-all: a storm got no nearer, and then thirty-four stand on the wall (" + (early ? "too early; " : "") + w.Said + ")");
                w.At = 34;
                MyTold won = w.A.Won("infantry", w.Now());
                Check(won != null && won.Text.StartsWith("infantry holds " + Wall) && !won.Text.Contains("after all") && w.A.Won("infantry", w.Now()) == null, "contract, what is told: that it is won is told besides, once, and without \"after all\" now (" + won?.Kind + ": " + won?.Text + ")");
                w = S();
                w.At = 34; w.Up = 34; w.Go(15);
                MyTold cut = w.A.NoWay("infantry", "the ladder is destroyed", w.Now());
                Check(w.Told.Count == 2 && cut != null && cut.Kind == "stuck" && cut.Text.Contains("the ladder is destroyed"), "contract, what is told: thirty-four got there after all, and now the ladder is destroyed: told, with the reason (" + w.Said + "; " + (cut?.Text ?? "nothing") + ")");
                // some were up already when the ladder broke: they are cut off there, and I am told of them
                w = new Way { Ahead = 40, Pace = 0, Storms = true, Up = 12 };
                w.Sent().Go(5);
                MyTold broke = w.A.NoWay("infantry", "the ladder is destroyed", w.Now());
                w.Go(8);
                bool soon = w.Told.Count > 0;
                w.Go(4);
                Check(broke != null && !soon && w.Told.Count == 1 && w.Told[0].What.Kind == "after all" && w.Told[0].What.Text.StartsWith("infantry: 12 of 100 men got to " + Wall + " after all"), "battle-my-sieges.after-all: the ladder breaks, and twelve are up already (" + (soon ? "too early; " : "") + broke?.Text + "; " + w.Said + ")");
                w = S();
                w.At = 30; w.Up = 30; w.Go(1);
                won = w.A.Won("infantry", w.Now());
                Check(w.Told.Count == 1 && won != null && won.Text.StartsWith("infantry holds " + Wall) && won.Text.Contains("after all"), "contract, what is told: won before that line had come: then it says \"after all\" itself (" + w.Said + "; " + won?.Kind + ": " + won?.Text + ")");
                w.Go(60);
                Check(w.Told.Count == 1, "contract, what is told: and after the win nothing more (" + w.Said + ")");
                w = S();
                w.Up = 4; w.Go(60);
                Check(w.Told.Count == 1, "contract, what is told: four on the wall are too few to be told of (" + w.Said + ")");
                w = S();
                w.At = 80; w.Up = 0; w.Go(60);
                Check(w.Told.Count == 1, "contract, what is told: eighty stand where their step sent them, and nobody at the side's place: that is no getting there (" + w.Said + ")");
                w = S();
                w.Up = null; w.Go(60);
                Check(w.Told.Count == 1, "contract, what is told: who stands there isn't known: nothing is told (" + w.Said + ")");
            }

            /// <summary>Along a line places are counted.</summary>
            public void AfterAllLine()
            {
                BattleFormation Row(int there, bool? noMore, int fallen, double ahead = 40) => new BattleFormation
                {
                    Name = "archers 3", Kind = "archers", Men = 108, Had = 108 + fallen, Fallen = fallen, Fled = 0, At = new[] { ahead, -80 }, Map = new[] { ahead, 80 }, Facing = new[] { 1.0, 0 }, Width = 20, Depth = 6, Speed = 0,
                    Places = 82, CanShoot = 0, Waiting = 26, WaitAt = "yard", Length = 60, HeldBy = 0, LeftOut = 0, There = there, Arrived = there >= 58, NoMore = noMore, Contact = new List<string>()
                };
                foreach (var (there, words) in new[] { (34, "archers 3: 34 of 82 places along the left wall are taken after all"), (78, "archers 3: 78 of 82 places along the left wall are taken after all") })
                {
                    var a = new BattleArrivals(); var said = new List<MyTold>();
                    BattleMoment M(double t, BattleFormation f) => new BattleMoment { T = t, Own = new List<BattleFormation> { f }, Theirs = new List<BattleFormation>() };
                    a.Sent("archers 3", "1", "along the left wall", There, M(0, Row(0, false, 0)));
                    for (double t = 0.5; t <= 50; t += 0.5) said.AddRange(a.Look(M(t, Row(0, null, 22))) ?? new List<MyTold>());
                    bool stuck = said.Count == 1 && said[0].Kind == "stuck";
                    for (double t = 50.5; t <= 70; t += 0.5) said.AddRange(a.Look(M(t, Row(there, t > 61, 22))) ?? new List<MyTold>());
                    Check(stuck && said.Count == 2 && said[1].Kind == "after all" && said[1].Text.StartsWith(words) && said[1].Text.Contains("22 fell on the way"), "battle-my-sieges.after-all: along a line its places are counted: " + there + " of 82 (" + Lines(said) + ")");
                }
            }

            public void NotStuck()
            {
                foreach (string why in new[] { "they march", "they fight", "they work the ram" })
                {
                    var w = new Way { Ahead = -500, Pace = why == "they march" ? 1 : 0, Fights = why == "they fight", Busy = why == "they work the ram" };
                    w.Sent().Go(300);
                    Check(!w.Told.Any(x => x.What.Kind == "stuck"), "battle-my-sieges.stuck-after: " + why + " for five minutes: nobody calls that stuck (" + w.Said + ")");
                }
                var stops = new Way { Ahead = 0 };
                stops.Sent().Go(400, x => x.Pace = (int)(x.T / 30) % 2 == 0 ? 0 : 0.5);
                Check(!stops.Told.Any(x => x.What.Kind == "stuck"), "battle-my-sieges.stuck-after: half a minute's stop and go, and nearer each time (" + stops.Said + ")");
            }

            public void NoWay()
            {
                Way w = new Way { Ahead = 40 }.Sent().Go(10);
                w.Men = 74; w.Fallen = 22;
                MyTold t = w.A.NoWay("infantry", "the ladder is destroyed", w.Now());
                Check(t != null && t.Kind == "stuck" && t.Formation == "infantry" && t.Text == "infantry can't get to " + Wall + ": the ladder is destroyed. 74 men, 22 fell.", "battle-my-sieges.told-of-orders: no way leads there any more: told with the reason, and how many are left (" + t?.Kind + ": " + t?.Text + ")");
                Check(w.A.NoWay("infantry", "the ladder is destroyed", w.Now()) == null, "contract, what is told: once");
                var some = new Way { Ahead = 98, Fights = true };
                some.Sent().Go(2); some.At = 20; some.Go(15);
                MyTold cut = some.A.NoWay("infantry", "the ladder is destroyed", some.Now());
                Check(some.Told.Count == 1 && some.Told[0].What.Kind == "partly" && cut != null && cut.Kind == "stuck", "contract, what is told: twenty got up, and then the ladder is destroyed: that is told too (" + some.Said + "; " + cut?.Text + ")");
                w.Pace = 0; w.Go(120);
                Check(w.Told.Count == 0, "contract, what is told: and afterwards nobody says that they are stuck as well (" + w.Said + ")");
                Check(w.A.NoWay("nobody", "why", w.Now()) == null, "contract, what is told: a formation that was sent nowhere has no way to miss");
            }

            /// <summary>A storm has arrived when it is won, not when the first stand on the wall.</summary>
            public void StormsAreWon()
            {
                Way w = new Way { Ahead = 40, Storms = true }.Sent().Go(10);
                w.At = 95; w.Go(60);
                Check(!w.Told.Any(t => t.What.Kind == "arrived"), "contract, what is told: 95 of a hundred stand on the wall in a storm: that isn't told as arrived yet, it is a fight (" + w.Said + ")");
                w.Men = 82; w.Fallen = 14; w.At = 82;
                MyTold won = w.A.Won("infantry", w.Now());
                Check(won != null && won.Kind == "arrived" && won.Text == "infantry holds " + Wall + ": 82 men, 14 fell on the way.", "contract, what is told: when it is won, it is (" + won?.Kind + ": " + won?.Text + ")");
                Way part = new Way { Ahead = 98, Storms = true, Men = 84 }.Sent().Go(2);
                part.Men = 80; part.Fallen = 4; part.At = 30;
                MyTold few = part.A.Won("infantry", part.Now());
                Check(few?.Text == "infantry holds " + Wall + ": 30 of 80 men, 4 fell on the way.", "contract, what is told: a storm can be won with thirty of eighty up there (" + few?.Text + ")");
                w.Storms = false; w.Go(60);
                Check(w.A.Won("infantry", w.Now()) == null && !w.Told.Any(t => t.What.Kind == "arrived"), "contract, what is told: once (" + w.Said + ")");
            }

            public void OverAndDone()
            {
                foreach (bool all in new[] { false, true })
                {
                    Way w = new Way { Ahead = 40 }.Sent().Go(10);
                    if (all) w.A.Clear(); else w.A.Over("infantry");
                    w.At = 100; w.Go(5); w.At = 0; w.Pace = 0; w.Go(120);
                    Check(w.Told.Count == 0 && w.A.Won("infantry", w.Now()) == null, "contract, what is told: " + (all ? "stopped" : "I took them back") + " on the way: nothing more is told of that order (" + w.Said + ")");
                }
                var gone = new Way { Ahead = 40 };
                gone.Sent().Go(5);
                gone.Men = 0; gone.Go(100);
                Check(gone.Told.Count == 0, "contract, what is told: a formation without men has neither arrived nor got stuck (" + gone.Said + ")");
            }

            public void Several()
            {
                var a = new BattleArrivals();
                BattleFormation F(string name, int there, int men = 100) { BattleFormation f = new Way(name) { At = there, Men = men, Ahead = 40 }.Me(); return f; }
                BattleMoment M(double t, params BattleFormation[] f) => new BattleMoment { T = t, Own = f.ToList(), Theirs = new List<BattleFormation>() };
                a.Sent("infantry", "1", Wall, There, M(0, F("infantry", 0), F("archers", 0)));
                a.Sent("archers", "2", "wall stretch 2", new[] { 90.0, 10 }, M(0, F("infantry", 0), F("archers", 0)));
                List<MyTold> first = a.Look(M(5, F("infantry", 0), F("archers", 81))), both = a.Look(M(6, F("infantry", 100), F("archers", 81)));
                Check(first.Count == 1 && first[0].Formation == "archers" && first[0].Text.Contains("wall stretch 2") && both.Count == 1 && both[0].Formation == "infantry" && both[0].Text.Contains(Wall), "contract, what is told: two formations on their way are two, each with its own place (" + Lines(first) + "; " + Lines(both) + ")");
                a.Sent("cavalry", "3", Wall, There, M(7, F("infantry", 100)));   // not on the field
                Check((a.Look(M(8, F("infantry", 100))) ?? new List<MyTold>()).Count == 0, "contract, what is told: one that isn't there throws nothing");
            }

            public void NotKnown()
            {
                Way w = new Way { Ahead = 40, Known = false }.Sent().Go(100);
                Check(!w.Told.Any(t => t.What.Kind == "arrived"), "battle-my-sieges.counted-by-men: how many stand there isn't known: nobody says that they have arrived (" + w.Said + ")");
                var a = new BattleArrivals();
                a.Sent(null, null, null, null, new BattleMoment());
                Check((a.Look(new BattleMoment()) ?? new List<MyTold>()).Count == 0, "contract, what is told: a moment of which nothing is known throws nothing");
            }

            /// <summary>One order in steps: the line names the place of the step they are on when it is told.</summary>
            public void StepByStep()
            {
                Way w = new Way { Ahead = 40 }.Sent("1", "behind the left wall").Go(5);
                w.A.Sent("infantry", "1", Wall, There, w.Now());
                w.At = 100; w.Go(3);
                Check(w.Told.Count == 1 && w.Told[0].What.Text.StartsWith("infantry: at " + Wall + ","), "contract, what is told: first behind the wall, then on it, all of one order: told is the place of the step they are on (" + w.Said + ")");
                Way none = new Way { Ahead = 98, Storms = true, Men = 80 }.Sent().Go(2);
                none.At = 0;
                MyTold t = none.A.Won("infantry", none.Now());
                Check(t == null || t.Text.Contains("0 of 80 men"), "contract, what is told: nobody of them stands there: never told as \"80 men\" (" + (t?.Text ?? "nothing") + ")");
            }

            /// <summary>Metres, and a place beside a formation, which may have gone on since.</summary>
            public void EveryPlace()
            {
                Check(BattleArrivals.Called(new BattleSpot { Point = new[] { 40.0, 10 } }) == "the place it was sent to", "contract, what is told: metres are called \"the place it was sent to\" (" + BattleArrivals.Called(new BattleSpot { Point = new[] { 40.0, 10 } }) + ")");
                string beside = BattleArrivals.Called(new BattleSpot { Of = "archers 2", Where = "behind", By = 10 });
                Check(beside == "its place 10 m behind archers 2", "contract, what is told: a place beside a formation is called so (" + beside + ")");
                foreach (var (moved, men, end) in new[] { (0.0, 60, "."), (9.0, 60, "."), (12.0, 60, "; archers 2 has gone on since."), (0.0, 0, "; archers 2 is gone since.") })
                {
                    var a = new BattleArrivals();
                    BattleFormation Him(double ahead, int there) => new BattleFormation { Name = "archers 2", Men = there, Had = 60, At = new[] { ahead, -70.0 }, Map = new[] { ahead, 70.0 }, Facing = new[] { 1.0, 0 }, Fallen = 0, Fled = 0 };
                    var w = new Way { Ahead = 40 };
                    BattleMoment M(double t, int there, double ahead, int n) { w.At = there; BattleMoment m = w.Now(); m.T = t; m.Own.Add(Him(ahead, n)); return m; }
                    a.Sent("infantry", "1", beside, There, M(0, 0, 50, 60), "archers 2");
                    a.Look(M(5, 0, 50, 60));
                    string got = Lines(a.Look(M(20, 80, 50 + moved, men)));
                    Check(got == "arrived: infantry: at its place 10 m behind archers 2, 80 of 100 men, nobody fell on the way" + end, "battle-my-sieges.every-place: beside archers 2, who " + (men == 0 ? "have fallen since" : moved == 0 ? "stand where they stood" : "stand " + moved + " m further on") + " (" + got + ")");
                }
            }

            /// <summary>My guards were ordered once and are mine again: they stand in no row of the lieutenant's, and are watched all the same.</summary>
            public void OrderedOnce()
            {
                var a = new BattleArrivals();
                var w = new Way("guards") { Ahead = 40, Men = 5 };
                BattleMoment without() => new BattleMoment { T = w.T, Own = new List<BattleFormation>(), Theirs = new List<BattleFormation>() };
                a.Sent("guards", "1", Wall, There, w.Now());
                w.T = 3;
                string early = Lines(a.Look(without(), null, null, n => n == "guards" ? w.Me() : null));
                w.T = 20; w.At = 5; w.Ahead = 100;
                string got = Lines(a.Look(without(), null, null, n => n == "guards" ? w.Me() : null));
                Check(early == "nothing" && got == "arrived: guards: at the left wall, 5 men, nobody fell on the way.", "battle-my-sieges.once-told: they get there, and I am told (" + got + ")");
            }

            /// <summary>An answer's entries for engines, as the module reads them.</summary>
            public void EnginesRead()
            {
                BattleAnswer R(string place, bool mine = true) => BattleAnswers.Read(("{'say': 'yes', 'place': [" + place + "]}").Replace('\'', '"'), mine: mine);
                BattleAnswer a = R("{'machine': 'ballista', 'at': 'engine place 2'}");
                Check(a.Faults.Count == 0 && a.Place.Count == 1 && a.Place[0].Machine == "ballista" && a.Place[0].Formation == null && a.Place[0].At?.Name == "engine place 2", "contract, before the siege: a ballista at the second place is read (" + string.Join("; ", a.Faults) + ")");
                a = R("{'machine': 'ballista', 'formation': 'infantry', 'at': 'engine place 2'}");
                Check(a.Faults.Count > 0 && a.Place.Count == 0, "contract, before the siege: an entry with a machine and a formation is a fault (" + string.Join("; ", a.Faults) + ")");
                foreach (string at in new[] { "[10, 20]", "{'behind': 'infantry', 'by': 10}" })
                {
                    a = R("{'machine': 'ballista', 'at': " + at + "}");
                    Check(a.Faults.Count > 0 && a.Place.Count == 0, "contract, before the siege: an engine stands at a place for engines, not at " + at + " (" + string.Join("; ", a.Faults) + ")");
                }
                a = R("{'machine': 'ballista'}");
                Check(a.Place.Count == 0, "contract, before the siege: an engine without a place is put nowhere (" + string.Join("; ", a.Faults) + ")");
                a = R("{'machine': 'ballista', 'at': 'engine place 2'}, {'formation': 'archers', 'at': 'left wall'}", false);
                Check(a.Place.All(p => p.Machine == null) && a.Faults.Count > 0, "contract, before the siege: for the enemy's agent an entry with a machine is refused (" + a.Place.Count + " left; " + string.Join("; ", a.Faults) + ")");
            }

            /// <summary>Five hundred marches made up by chance: at most one word for each order, and "arrived" only with men there.</summary>
            public void LongSieges()
            {
                var wrong = new List<string>();
                int arrived = 0, stuck = 0, partly = 0, afterAll = 0;
                for (int seed = 1; seed <= 500 && wrong.Count < 3; seed++)
                {
                    var r = new Random(seed);
                    int? room = r.Next(2) == 0 ? r.Next(5, 60) : (int?)null;
                    Way w = new Way { Ahead = r.Next(60), Men = r.Next(6, 200), Room = room }.Sent();
                    for (int k = 0; k < 30; k++)
                    {
                        w.Pace = r.Next(3) == 0 ? 0 : r.Next(1, 4); w.Fights = r.Next(3) == 0;
                        int most = Math.Min(w.Men, room ?? 999);
                        if (w.Ahead >= 98) w.At = Math.Min(most, w.At + r.Next(0, 30));
                        if (w.Men > 10 && r.Next(4) == 0) { int lose = r.Next(4); w.Men -= lose; w.Fallen += lose; w.At = Math.Min(w.At, Math.Min(w.Men, room ?? 999)); }
                        int had = w.Told.Count;
                        w.Go(r.Next(1, 25));
                        string kinds = string.Join(" ", w.Told.Select(t => t.What.Kind));
                        if (!new[] { "", "arrived", "stuck", "partly", "partly arrived", "partly stuck", "stuck after all", "partly stuck after all" }.Contains(kinds)) { wrong.Add("march " + seed + ": " + w.Said); break; }
                        foreach (MyTold t in w.Told.Skip(had).Select(x => x.What))
                        {
                            if (t.Kind == "arrived") arrived++; else if (t.Kind == "stuck") stuck++; else if (t.Kind == "after all") afterAll++; else partly++;
                            if (t.Kind != "stuck" && !System.Text.RegularExpressions.Regex.IsMatch(t.Text, @"\d+( of \d+)? men")) wrong.Add("march " + seed + ": no number: " + t.Text);
                        }
                    }
                }
                Check(wrong.Count == 0 && arrived > 100 && partly > 30 && afterAll > 5, "battle-my-sieges.told-of-orders: five hundred marches made up by chance, " + arrived + " arrived, " + partly + " in part, " + stuck + " stuck and " + afterAll + " there after all: each once for an order, nothing after an arrival, and always with its number (" + (wrong.Count == 0 ? "nothing wrong" : string.Join(" | ", wrong)) + ")");
            }
        }
    }
}
