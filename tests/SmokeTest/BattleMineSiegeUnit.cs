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
                foreach (Action part in new Action[] { bench.Arrive, bench.HowMany, bench.NoRoom, bench.OnceForAnOrder, bench.FewWhoStay, bench.Stuck, bench.NotStuck, bench.NoWay, bench.StormsAreWon, bench.OverAndDone, bench.Several, bench.NotKnown, bench.LongSieges })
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

            /// <summary>That nobody fell may be said or left out.</summary>
            private static bool Reads(string text, string want) => text == want || text == want.TrimEnd('.') + ", nobody fell on the way.";
            private static string Lines(IEnumerable<MyTold> t) => t == null || !t.Any() ? "nothing" : string.Join(" / ", t.Select(x => x.Kind + ": " + x.Text));

            /// <summary>One formation on its way, looked at twice a second.</summary>
            private sealed class Way
            {
                public readonly BattleArrivals A = new BattleArrivals();
                public readonly List<(double T, MyTold What)> Told = new List<(double, MyTold)>();
                public double T, Ahead, Pace = 2;
                public int Men = 100, Fallen, At;                       // At: how many stand at the place
                public bool Fights, Busy, Storms, Known = true;
                public readonly string Name;
                public Way(string name = "infantry") { Name = name; }

                public BattleFormation Me() => new BattleFormation { Name = Name, Kind = "infantry", Men = Men, Had = Men + Fallen, Fallen = Fallen, Fled = 0, At = new[] { Ahead, -80.0 }, Map = new[] { Ahead, 80.0 }, Facing = new[] { 1.0, 0 }, Heading = new[] { 1.0, 0 }, Width = 20, Depth = 6, Speed = Pace, Contact = Fights ? new List<string> { "their infantry" } : new List<string>(), There = Known ? At : (int?)null };
                public BattleMoment Now() => new BattleMoment { T = T, Own = new List<BattleFormation> { Me() }, Theirs = new List<BattleFormation>() };
                public Way Sent(string key = "1", string place = Wall, int? room = null) { A.Sent(Name, key, place, There, room, Now()); return this; }
                public Way Go(double seconds, Action<Way> script = null)
                {
                    for (double end = T + seconds; T < end - 0.01; )
                    {
                        T += 0.5;
                        Ahead = Math.Min(100, Ahead + Pace * 0.5);
                        script?.Invoke(this);
                        foreach (MyTold t in A.Look(Now(), f => Busy, f => Storms) ?? new List<MyTold>()) Told.Add((T, t));
                    }
                    return this;
                }
                public string Said => Told.Count == 0 ? "nothing told" : string.Join(" / ", Told.Select(t => t.T.ToString("0.#", CultureInfo.InvariantCulture) + " s " + t.What.Kind + ": " + t.What.Text));
            }

            public void Arrive()
            {
                Way w = new Way { Ahead = 40 }.Sent().Go(20);
                bool quiet = w.Told.Count == 0;
                w.At = 79; w.Go(3);
                bool most = w.Told.Count == 0;
                w.At = 80; double t = w.T; w.Go(3);
                Check(quiet && most && w.Told.Count == 1 && w.Told[0].What.Kind == "arrived" && w.Told[0].T <= t + 0.5 && w.Told[0].What.Formation == "infantry" && w.Told[0].What.Text.StartsWith("infantry: at " + Wall + ", 80 of 100 men"), "battle-my-sieges.arrived: on the way nothing is told, nor with 79 of a hundred there; with 80, four fifths, they have arrived (" + w.Said + ")");
                Check(w.Told.Count == 1 && w.Told[0].What.Text.Contains("the others haven't got there"), "contract, what is told: and that the others haven't got there (" + w.Said + ")");
                w = new Way { Ahead = 40 }.Sent();
                w.At = 100; w.Go(2);
                Check(w.Told.Count == 1 && Reads(w.Told[0].What.Text, "infantry: at " + Wall + ", 100 men."), "contract, what is told: all are there and nobody fell: just that (" + w.Said + ")");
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
                Way w = new Way { Ahead = 40, Men = 168 }.Sent(room: 22).Go(10);
                w.At = 17; w.Go(2);
                bool early = w.Told.Count > 0;
                w.At = 20; w.Go(2);
                Check(!early && w.Told.Count == 1 && w.Told[0].What.Kind == "arrived" && Reads(w.Told[0].What.Text, "infantry: at " + Wall + ", 20 of 168 men, there is no room for more."), "battle-my-sieges.arrived: the stretch has room for 22: with 20 of 168 up there they have arrived, and I read that there is no room for more (" + w.Said + ")");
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

            /// <summary>Some found their way up, and nobody more comes.</summary>
            public void FewWhoStay()
            {
                foreach (var (men, there, told) in new[] { (100, 5, true), (100, 4, false), (3, 3, true), (100, 40, true) })
                {
                    Way w = new Way { Ahead = 98, Men = men, Pace = 0, Fights = true }.Sent().Go(2);   // in a fight, so that nobody calls them stuck
                    w.At = there; w.Go(9);
                    bool early = w.Told.Count > 0 && there < men * 0.8;
                    w.Go(3);
                    Check(!early && w.Told.Count(t => t.What.Kind == "arrived") == (told ? 1 : 0), "battle-my-sieges.arrived: " + there + " of " + men + " stand there and for ten seconds nobody more has come: " + (told ? "that is all who will" : "too few to say so") + " (" + (early ? "too early; " : "") + w.Said + ")");
                }
                Way more = new Way { Ahead = 98, Men = 100, Fights = true }.Sent();
                more.Go(30, x => x.At = Math.Min(70, (int)(x.T * 2)));   // one more each half second: they are still coming
                Check(more.Told.Count == 0, "battle-my-sieges.arrived: as long as more come it isn't over (" + more.Said + ")");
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
                Check(w.Told.Count == 1, "contract, what is told: once (" + w.Said + ")");
                // crawling: a metre in half a minute is no getting nearer
                w = new Way { Ahead = 40, Pace = 0.03 }.Sent().Go(60);
                Check(w.Told.Count == 1 && w.Told[0].What.Kind == "stuck", "battle-my-sieges.stuck-after: two metres in a minute is standing still, too (" + w.Said + ")");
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
                Check(won != null && won.Kind == "arrived" && won.Text.StartsWith("infantry: at " + Wall + ", 82 men, 14 fell on the way"), "contract, what is told: when it is won, it is (" + won?.Kind + ": " + won?.Text + ")");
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
                a.Sent("infantry", "1", Wall, There, null, M(0, F("infantry", 0), F("archers", 0)));
                a.Sent("archers", "2", "wall stretch 2", new[] { 90.0, 10 }, 22, M(0, F("infantry", 0), F("archers", 0)));
                List<MyTold> first = a.Look(M(5, F("infantry", 0), F("archers", 21))), both = a.Look(M(6, F("infantry", 100), F("archers", 21)));
                Check(first.Count == 1 && first[0].Formation == "archers" && first[0].Text.Contains("wall stretch 2") && both.Count == 1 && both[0].Formation == "infantry" && both[0].Text.Contains(Wall), "contract, what is told: two formations on their way are two, each with its own place (" + Lines(first) + "; " + Lines(both) + ")");
                a.Sent("cavalry", "3", Wall, There, null, M(7, F("infantry", 100)));   // not on the field
                Check((a.Look(M(8, F("infantry", 100))) ?? new List<MyTold>()).Count == 0, "contract, what is told: one that isn't there throws nothing");
            }

            public void NotKnown()
            {
                Way w = new Way { Ahead = 40, Known = false }.Sent().Go(100);
                Check(!w.Told.Any(t => t.What.Kind == "arrived"), "battle-my-sieges.counted-by-men: how many stand there isn't known: nobody says that they have arrived (" + w.Said + ")");
                var a = new BattleArrivals();
                a.Sent(null, null, null, null, null, new BattleMoment());
                Check((a.Look(new BattleMoment()) ?? new List<MyTold>()).Count == 0, "contract, what is told: a moment of which nothing is known throws nothing");
            }

            /// <summary>Five hundred marches made up by chance: at most one word for each order, and "arrived" only with men there.</summary>
            public void LongSieges()
            {
                var wrong = new List<string>();
                int arrived = 0, stuck = 0;
                for (int seed = 1; seed <= 500 && wrong.Count < 3; seed++)
                {
                    var r = new Random(seed);
                    int? room = r.Next(2) == 0 ? r.Next(5, 60) : (int?)null;
                    Way w = new Way { Ahead = r.Next(60), Men = r.Next(6, 200) }.Sent(room: room);
                    for (int k = 0; k < 30; k++)
                    {
                        w.Pace = r.Next(3) == 0 ? 0 : r.Next(1, 4); w.Fights = r.Next(3) == 0;
                        int most = Math.Min(w.Men, room ?? 999);
                        if (w.Ahead >= 98) w.At = Math.Min(most, w.At + r.Next(0, 30));
                        if (w.Men > 10 && r.Next(4) == 0) { int lose = r.Next(4); w.Men -= lose; w.Fallen += lose; w.At = Math.Min(w.At, Math.Min(w.Men, room ?? 999)); }
                        int had = w.Told.Count;
                        w.Go(r.Next(1, 25));
                        if (w.Told.Count > 1) { wrong.Add("march " + seed + ": " + w.Said); break; }
                        if (w.Told.Count > had)
                        {
                            MyTold t = w.Told.Last().What;
                            if (t.Kind == "arrived") { arrived++; if (w.At < Math.Min(5, w.Men) && w.At < 0.8 * most) wrong.Add("march " + seed + ": arrived with " + w.At + " of " + w.Men + " (" + t.Text + ")"); }
                            else if (t.Kind == "stuck") stuck++; else wrong.Add("march " + seed + ": " + t.Kind);
                        }
                    }
                }
                Check(wrong.Count == 0 && arrived > 100, "battle-my-sieges.told-of-orders: five hundred marches made up by chance, " + arrived + " arrived and " + stuck + " stuck: one word for each order at most, and none of an arrival without men (" + (wrong.Count == 0 ? "nothing wrong" : string.Join(" | ", wrong)) + ")");
            }
        }
    }
}
