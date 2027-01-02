using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using BannerlordAgents.Battle;
using Newtonsoft.Json.Linq;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// The unit battle-attack (ontology/contracts/battle-attack.md) as far as it needs no game: when the enemy's agent is the attacker, what counts as an attack, when it stands idle, what it is asked then, and what
        /// follows on its answer. Written from the entries and the contract alone; each check begins with the id of the entry it tests, or with "contract" and its section.
        /// </summary>
        private static void BattleAttackUnitTests()
        {
            CultureInfo was = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("de-DE");
                var bench = new BattleAttackBench();
                foreach (Action part in new Action[]
                {
                    bench.WhoAttacks, bench.UnderWay, bench.Marching, bench.EnoughMen, bench.WhatItComesTo, bench.ComesToByChance,
                    bench.TheClock, bench.AttackSetsItBack, bench.MarchStopsIt, bench.RetreatStopsIt, bench.MyLosses, bench.NobodyThere, bench.NotKnown, bench.OtherNumbers, bench.IdleByChance,
                    bench.Asked, bench.Acts, bench.MayWait, bench.WaitsTooLong, bench.WaitsUsedUp, bench.MarchIsAWait, bench.ToAndFro, bench.ToldAgain, bench.HandsOver, bench.PutOff, bench.Closed, bench.Quiet, bench.Unasked, bench.Unheard, bench.WithoutRetreat,
                    bench.NoWaits, bench.AskedByChance, bench.TheBridge, bench.AsItComes, bench.TheAnswer, bench.WhatItIsTold, bench.TheSettings
                })
                {
                    try { part(); }
                    catch (Exception e) { Check(false, "contract: nothing here throws, but " + part.Method.Name + " ended with " + (e.InnerException ?? e).GetType().Name + ": " + (e.InnerException ?? e).Message + " " + (e.StackTrace ?? "").Split('\n').FirstOrDefault()?.Trim()); }
                }
            }
            finally { CultureInfo.CurrentCulture = was; }
        }

        private sealed class BattleAttackBench
        {
            private const string Storm = "storm of a castle or town", Field = "field battle", Village = "battle at a village", Sally = "sally from a besieged place", Camp = "battle at a siege camp";
            private static string Q(string s) => s == null ? "nothing" : "\"" + s + "\"";
            private static string N(double d) => d.ToString("0.###", CultureInfo.InvariantCulture);

            // ---------- 1. the attacker, and an attack under way ----------

            public void WhoAttacks()
            {
                foreach (string kind in new[] { Field, Village, Sally, Camp })
                {
                    Check(BattleAttack.Attacker(kind, "attacker", false), (kind == Sally ? "battle-attack.sally" : "battle-attack.told") + ": " + kind + ", and its side attacks: it is the attacker");
                    Check(!BattleAttack.Attacker(kind, "defender", false), "battle-attack.told: " + kind + ", and its side defends: it isn't");
                }
                Check(BattleAttack.Attacker(Storm, "attacker", true) && !BattleAttack.Attacker(Storm, "defender", true), "battle-attack.told: who storms a castle or town is the attacker, who holds its walls isn't");
                foreach (string kind in new[] { null, "", " ", "something new", "ambush" })
                    Check(!BattleAttack.Attacker(kind, "attacker", false), "battle-attack.not-known: a battle in the open called " + Q(kind) + ": it isn't known to be the attacker");
                foreach (string side in new[] { null, "", "both", "attackers" })
                    Check(!BattleAttack.Attacker(Field, side, false) && !BattleAttack.Attacker(Storm, side, true), "battle-attack.not-known: its side is " + Q(side) + ": it isn't known to be the attacker, in the open or in a storm");
            }

            private static readonly string[] AttackWords = { "charge", "advance", "storm", "strike" }, OtherWords = { "go", "shape", "shoot from", "fall back", "retreat", "stop", "follow", "hold side", "take back", "work", "leave", "rules", "", "something new", null };

            public void UnderWay()
            {
                foreach (string order in AttackWords) Check(BattleAttack.UnderWay(false, order, false), "battle-attack.under-way: its order is " + Q(order) + ": an attack is under way");
                foreach (string order in OtherWords) Check(!BattleAttack.UnderWay(false, order, false), "battle-attack.under-way: its order is " + Q(order) + ", and it touches nobody: none is");
                foreach (string order in AttackWords.Concat(OtherWords)) Check(BattleAttack.UnderWay(true, order, false), "battle-attack.under-way: it is in contact, with the order " + Q(order) + ": one is");
                Check(BattleAttack.UnderWay(false, "work", true), "battle-attack.under-way: it takes a ram or a tower along: one is");
                Check(!BattleAttack.UnderWay(false, "work", false), "battle-attack.under-way: it works an engine where it stands: none is");
            }

            public void Marching()
            {
                foreach (string order in new[] { "go", "shape", "shoot from" })
                {
                    Check(BattleAttack.Marches(order, 20) && BattleAttack.Marches(order, 300) && !BattleAttack.Marches(order, 19.9), "battle-attack.nearer: " + Q(order) + " to a place 20 m nearer to my closest formation is a march nearer, to one 19.9 m nearer it isn't");
                    Check(!BattleAttack.Marches(order, 0) && !BattleAttack.Marches(order, -60), "battle-attack.march-nearer: " + Q(order) + " to where it stands, or farther away, is none");
                    Check(!BattleAttack.Marches(order, null), "battle-attack.march-nearer: " + Q(order) + " when none of my formations is known is none");
                    Check(BattleAttack.Marches(order, 5, 5) && !BattleAttack.Marches(order, 40, 41), "battle-attack.nearer: " + Q(order) + ", and another number for how much nearer: that one counts");
                }
                foreach (string order in new[] { "charge", "advance", "fall back", "retreat", "stop", "follow", "hold side", "work", "leave", "", null })
                    Check(!BattleAttack.Marches(order, 100), "battle-attack.march-nearer: " + Q(order) + " is no march to a place");
                foreach (string order in new[] { "go", "shape", "shoot from" }) Check(!BattleAttack.UnderWay(false, order, false), "battle-attack.march-nearer: and " + Q(order) + " alone is no attack");
            }

            public void EnoughMen()
            {
                Check(BattleAttack.Enough(25, 100) && !BattleAttack.Enough(24, 100) && BattleAttack.Enough(100, 100), "battle-attack.enough-men: of 100 men 25 are enough, 24 aren't");
                Check(!BattleAttack.Enough(0, 100) && !BattleAttack.Enough(0, 0) && !BattleAttack.Enough(5, 0) && !BattleAttack.Enough(0, 100, 0), "battle-attack.enough-men: nobody is never enough, and where nobody stands nothing is");
                Check(BattleAttack.Enough(1, 3) && !BattleAttack.Enough(1, 5), "battle-attack.enough-men: one of three is, one of five isn't");
                Check(BattleAttack.Enough(50, 100, 0.5) && !BattleAttack.Enough(49, 100, 0.5) && BattleAttack.Enough(100, 100, 1) && !BattleAttack.Enough(99, 100, 1), "battle-attack.enough-men: another share counts in its place");
            }

            private static BattleActing F(int men, bool attacks = false, bool marches = false, bool retreats = false) => new BattleActing { Men = men, Attacks = attacks, Marches = marches, Retreats = retreats };
            private static BattleActing A(int men) => F(men, true);
            private static BattleActing M(int men) => F(men, false, true);
            private static BattleActing R(int men) => F(men, false, false, true);

            public void WhatItComesTo()
            {
                void Is(string rule, string what, BattleActs want, params BattleActing[] all) { BattleActs got = BattleAttack.Of(all); Check(got == want, rule + ": " + what + ": " + want + " (" + got + ")"); }
                Is("battle-attack.acts", "everybody charges", BattleActs.Attacks, A(300), A(200));
                Is("battle-attack.acts", "a quarter charges, the others stand", BattleActs.Attacks, A(100), F(300));
                Is("battle-attack.acts", "one man less than a quarter charges", BattleActs.Neither, A(99), F(301));
                Is("battle-attack.acts", "everybody stands", BattleActs.Neither, F(300), F(200));
                Is("battle-attack.march-is-wait", "everybody marches nearer, nobody attacks", BattleActs.Marches, M(300), M(200));
                Is("battle-attack.march-is-wait", "a tenth charges, and a fifth marches nearer: together they are enough, but it is no attack", BattleActs.Marches, A(100), M(200), F(700));
                Is("battle-attack.march-is-wait", "a tenth charges, and a tenth marches nearer: too few", BattleActs.Neither, A(100), M(100), F(800));
                Is("battle-attack.acts", "a quarter charges, the others march nearer: an attack", BattleActs.Attacks, A(100), M(300));
                Is("battle-attack.retreat-men", "three quarters are on a retreat, a rearguard stands", BattleActs.Retreats, R(300), F(100));
                Is("battle-attack.retreat-men", "one man less than three quarters is, and the others stand", BattleActs.Neither, R(299), F(101));
                Is("battle-attack.retreat-men", "three quarters are on a retreat, and the rearguard charges to cover them", BattleActs.Retreats, R(300), A(100));
                Is("battle-attack.acts", "half are on a retreat, and half charge", BattleActs.Attacks, R(200), A(200));
                Is("battle-attack.acts", "everybody retreats", BattleActs.Retreats, R(10));
                Is("contract 1, Of", "formations without men don't count: the one that has some stands", BattleActs.Neither, F(300), A(0), R(0), M(0));
                Is("contract 1, Of", "nobody is left", BattleActs.Neither, R(0), A(0));
                Is("contract 1, Of", "no formation at all", BattleActs.Neither);
                Is("contract 1, Of", "one that attacks and marches is counted once: 20 of 100 are too few", BattleActs.Neither, F(20, true, true), F(80));
            }

            public void ComesToByChance()
            {
                var rnd = new Random(11); int wrong = 0; string first = null; var seen = new HashSet<BattleActs>();
                for (int k = 0; k < 4000; k++)
                {
                    var all = Enumerable.Range(0, 1 + rnd.Next(7)).Select(_ => { int w = rnd.Next(5); return F(rnd.Next(6) == 0 ? 0 : rnd.Next(1, 400), w == 0, w == 1, w == 2); }).ToList();
                    double share = new[] { 0.25, 0.25, 0.5, 0.125 }[rnd.Next(4)], retreat = new[] { 0.75, 0.75, 0.5, 1 }[rnd.Next(4)];
                    int men = all.Sum(f => f.Men), a = all.Where(f => f.Attacks).Sum(f => f.Men), m = all.Where(f => f.Marches).Sum(f => f.Men), r = all.Where(f => f.Retreats).Sum(f => f.Men);
                    BattleActs want = r > 0 && r >= retreat * men ? BattleActs.Retreats : a > 0 && a >= share * men ? BattleActs.Attacks : a + m > 0 && a + m >= share * men ? BattleActs.Marches : BattleActs.Neither, got = BattleAttack.Of(all, share, retreat);
                    seen.Add(want);
                    if (got != want) { wrong++; first = first ?? a + " attack, " + m + " march, " + r + " retreat of " + men + ": " + got + " and not " + want; }
                }
                Check(wrong == 0 && seen.Count == 4, "battle-attack.acts: four thousand answers by chance come to what their men do (" + wrong + " otherwise" + (first == null ? "" : ", first " + first) + ")");
            }

            // ---------- 2. standing idle ----------

            private const int Men = 1000, Mine = 3000;
            private static BattleStanding See(BattleIdle i, double t, int attack = 0, int march = 0, int retreat = 0, int lost = 0, int men = Men, int mine = Mine) => i.Look(t, men, attack, march, retreat, mine, lost);
            /// <summary>Looks twice a second, from (without it) to (with it).</summary>
            private static BattleStanding Stands(BattleIdle i, double from, double to, int attack = 0, int march = 0, int retreat = 0, int lost = 0) { BattleStanding s = i.Stand; for (double t = from + 0.5; t <= to + 1e-9; t += 0.5) s = See(i, t, attack, march, retreat, lost); return s; }
            private static bool About(double a, double b, double by = 0.6) => Math.Abs(a - b) <= by;

            public void TheClock()
            {
                var i = new BattleIdle(180);
                Check(See(i, 40) == BattleStanding.Stands && i.For == 0, "contract 2: the clock begins with the first look, whatever the time is (" + i.Stand + ", " + N(i.For) + " s)");
                BattleStanding s = Stands(i, 40, 219.5);
                Check(s == BattleStanding.Stands && About(i.For, 179.5), "battle-attack.idle-after: it stands for just under three minutes: not idle yet (" + s + ", " + N(i.For) + " s)");
                s = Stands(i, 219.5, 220);
                Check(s == BattleStanding.Idle && i.Stand == BattleStanding.Idle && About(i.For, 180), "battle-attack.idle-after: with the third minute it is (" + s + ", " + N(i.For) + " s)");
                s = Stands(i, 220, 400);
                Check(s == BattleStanding.Idle && About(i.For, 360), "battle-attack.idle: and stays so as long as nothing happens (" + s + ", " + N(i.For) + " s)");
            }

            public void AttackSetsItBack()
            {
                var i = new BattleIdle(180);
                See(i, 0); Stands(i, 0, 300);
                BattleStanding s = See(i, 300.5, attack: 250);
                Check(s == BattleStanding.Fights && i.For == 0, "battle-attack.idle: a quarter of its men attack: it fights, and the time begins anew (" + s + ", " + N(i.For) + " s)");
                s = Stands(i, 300.5, 480);
                Check(s == BattleStanding.Stands, "battle-attack.idle: they are thrown back: not idle before three minutes are over again (" + s + ", " + N(i.For) + " s)");
                s = Stands(i, 480, 481);
                Check(s == BattleStanding.Idle, "battle-attack.idle: and then it is (" + s + ", " + N(i.For) + " s)");
                s = See(i, 481.5, attack: 249);
                Check(s == BattleStanding.Idle && i.For > 180, "battle-attack.enough-men: 249 of its 1,000 men charge: too few, it is idle all the same (" + s + ", " + N(i.For) + " s)");
            }

            public void MarchStopsIt()
            {
                var i = new BattleIdle(180);
                See(i, 0); Stands(i, 0, 120);
                BattleStanding s = Stands(i, 120, 220, march: 250);
                Check(s == BattleStanding.Moves && About(i.For, 120), "battle-attack.idle: it stood for two minutes and marches nearer for a hundred seconds: the time stands still, it isn't set back (" + s + ", " + N(i.For) + " s)");
                s = Stands(i, 220, 279);
                Check(s == BattleStanding.Stands, "battle-attack.idle: it stands again: the time goes on from where it was (" + s + ", " + N(i.For) + " s)");
                s = Stands(i, 279, 281);
                Check(s == BattleStanding.Idle, "battle-attack.idle: a minute later it is idle (" + s + ", " + N(i.For) + " s)");
                s = Stands(i, 281, 300, march: 600);
                Check(s == BattleStanding.Moves, "battle-attack.no-asking: an idle army that marches nearer isn't idle while it does (" + s + ")");
                s = See(i, 300.5);
                Check(s == BattleStanding.Idle, "battle-attack.put-off: and is at once when it stops (" + s + ", " + N(i.For) + " s)");
                s = See(i, 301, attack: 100, march: 150);
                Check(s == BattleStanding.Moves, "battle-attack.idle: a tenth attacks and some march nearer, a quarter in all: it moves (" + s + ")");
                s = See(i, 301.5, attack: 100, march: 149);
                Check(s == BattleStanding.Idle, "battle-attack.enough-men: with one man less it doesn't (" + s + ")");
                s = See(i, 302, attack: 250, march: 700);
                Check(s == BattleStanding.Fights && i.For == 0, "battle-attack.idle: a quarter attacks, and the others march nearer: that is an attack (" + s + ", " + N(i.For) + " s)");
            }

            public void RetreatStopsIt()
            {
                var i = new BattleIdle(180);
                See(i, 0); Stands(i, 0, 200);
                BattleStanding s = Stands(i, 200, 300, retreat: 750);
                Check(s == BattleStanding.Moves && About(i.For, 200), "battle-attack.no-asking: three quarters of its men are on a retreat: nothing is to be asked of it, and the time stands still (" + s + ", " + N(i.For) + " s)");
                s = See(i, 300.5, retreat: 749);
                Check(s == BattleStanding.Idle, "battle-attack.retreat-men: with one man less it is idle (" + s + ")");
            }

            public void MyLosses()
            {
                // two percent of my 3,000 are 60
                var i = new BattleIdle(180);
                See(i, 0); Stands(i, 0, 170);
                BattleStanding s = Stands(i, 170, 250, lost: 60);
                Check(s == BattleStanding.Fights && About(i.For, 250), "battle-attack.idle-losses: it stands and shoots, and 60 of my 3,000 are lost within three minutes: it isn't idle, though no attack is under way, and the time runs on (" + s + ", " + N(i.For) + " s)");
                s = Stands(i, 250, 340, lost: 60);
                Check(s == BattleStanding.Fights, "battle-attack.idle-losses: that holds as long as they fell within the last three minutes (" + s + ")");
                s = Stands(i, 340, 355, lost: 60);
                Check(s == BattleStanding.Idle, "battle-attack.idle-losses: after that it is idle at once (" + s + ", " + N(i.For) + " s)");
                i = new BattleIdle(180);
                See(i, 0);
                s = Stands(i, 0, 250, lost: 59);
                Check(s == BattleStanding.Idle, "battle-attack.idle-losses: 59 are too few (" + s + ")");
                // slowly: many in all, few in any three minutes
                i = new BattleIdle(180); s = BattleStanding.Stands;
                for (double t = 0; t <= 1200; t += 0.5) s = See(i, t, lost: (int)(t / 6));
                Check(s == BattleStanding.Idle, "battle-attack.idle-losses: 200 of mine fell in twenty minutes, but never more than 31 in three: it is idle (" + s + ")");
            }

            public void NobodyThere()
            {
                var i = new BattleIdle(180);
                See(i, 0); Stands(i, 0, 300);
                BattleStanding s = See(i, 300.5, men: 0);
                Check(s == BattleStanding.Stands && i.For == 0, "battle-attack.no-asking: nobody of its men is on the field: it isn't idle, and the clock begins anew (" + s + ", " + N(i.For) + " s)");
                s = Stands(i, 300.5, 470);
                Check(s == BattleStanding.Stands, "battle-attack.no-asking: new men come: they have their three minutes (" + s + ", " + N(i.For) + " s)");
                s = Stands(i, 470, 481.5);
                Check(s == BattleStanding.Idle, "battle-attack.idle: and are idle after them (" + s + ")");
            }

            public void NotKnown()
            {
                foreach (var (what, mine, lost) in new[] { ("my losses aren't known", Mine, -1), ("nor how many men I have", -1, -1), ("I have none", 0, 0), ("nor how many men I have, but my losses are", -1, 500) })
                {
                    var i = new BattleIdle(180); BattleStanding s = BattleStanding.Fights;
                    for (double t = 0; t <= 181; t += 0.5) s = See(i, t, lost: lost, mine: mine);
                    Check(s == BattleStanding.Idle, "contract 2: " + what + ": only the clock counts (" + s + ")");
                }
            }

            public void OtherNumbers()
            {
                var i = new BattleIdle(60, 0.1, 0.5, 1);
                See(i, 0);
                BattleStanding s = Stands(i, 0, 59);
                bool before = s == BattleStanding.Stands;
                s = Stands(i, 59, 60);
                Check(before && s == BattleStanding.Idle, "battle-attack.idle-after: set to a minute, a minute counts (" + s + ")");
                Check(See(i, 60.5, attack: 499) == BattleStanding.Idle && See(i, 61, retreat: 999) == BattleStanding.Idle && See(i, 61.5, lost: 299) == BattleStanding.Idle, "contract 2: with other shares, half, all and a tenth, one man less than each changes nothing");
                Check(See(i, 62, lost: 300) == BattleStanding.Fights && See(i, 62.5, lost: 300, retreat: 1000) == BattleStanding.Fights && See(i, 63, attack: 500) == BattleStanding.Fights && i.For == 0, "contract 2: and as many as each say do");
            }

            /// <summary>Six hundred battles by chance beside a plain account of my own of what the entries say.</summary>
            public void IdleByChance()
            {
                var rnd = new Random(230); int wrong = 0, idle = 0, looks = 0; string first = null;
                for (int k = 0; k < 600; k++)
                {
                    double after = new[] { 60, 180, 300 }[rnd.Next(3)], losses = new[] { 0.02, 0.05 }[rnd.Next(2)];
                    var i = new BattleIdle(after, losses);
                    var fell = new List<(double T, int Lost)>(); double clock = 0, was = 0, t = rnd.Next(40); int lost = 0, a = 0, m = 0, r = 0, men = Men; bool begun = false;
                    for (int n = 0; n < 500; n++, was = t, t += rnd.Next(1, 8) * 0.25)
                    {
                        if (rnd.Next(25) == 0) { a = rnd.Next(3) == 0 ? rnd.Next(500) : 0; m = rnd.Next(3) == 0 ? rnd.Next(500) : 0; r = rnd.Next(6) == 0 ? rnd.Next(1000 - a - m) : 0; }
                        if (rnd.Next(120) == 0) men = men == 0 ? Men : 0;
                        if (n > 0 && rnd.Next(12) == 0) lost += rnd.Next(12);
                        fell.Add((t, lost));
                        bool field = men > 0, attacks = field && a >= 250, moves = field && (a + m >= 250 || r >= 750);
                        int then = fell.Where(f => f.T <= t - after).Select(f => f.Lost).DefaultIfEmpty(0).Last();
                        int gone = lost - then, more = lost - fell.Where(f => f.T <= t - after - 2).Select(f => f.Lost).DefaultIfEmpty(0).Last(), less = lost - fell.First(f => f.T >= t - after - 1e-9).Lost;
                        if (fell[0].T >= t - after - 1e-9) less = lost;   // the battle isn't that old yet
                        double need = losses * Mine;
                        bool sure = more >= need == less >= need;   // at the very edge of the time either is right
                        bool heavy = gone >= need;
                        if (!field || !begun || attacks) clock = 0; else if (!moves) clock += t - was;   // while it marches nearer the time stands still, whatever falls meanwhile
                        BattleStanding want = !field ? BattleStanding.Stands : attacks || heavy ? BattleStanding.Fights : moves ? BattleStanding.Moves : clock >= after ? BattleStanding.Idle : BattleStanding.Stands;
                        BattleStanding got = i.Look(t, men, field ? a : 0, field ? m : 0, field ? r : 0, Mine, lost);
                        begun = true; looks++;
                        if (!sure) { if (moves && !attacks) clock = i.For; continue; }
                        if (got == BattleStanding.Idle) idle++;
                        if (got == want && Math.Abs(i.For - clock) < 1e-6) continue;
                        wrong++; first = first ?? "battle " + k + ", " + N(t) + " s: " + got + " after " + N(i.For) + " s and not " + want + " after " + N(clock) + " (" + a + " attack, " + m + " march, " + r + " retreat, " + gone + " of mine lost)";
                        clock = i.For;
                    }
                }
                Check(wrong == 0 && idle > 1000, "battle-attack.idle: six hundred battles by chance, " + looks + " looks: it fights, moves, stands or is idle as the entries say (" + wrong + " otherwise, " + idle + " idle" + (first == null ? "" : ", first " + first) + ")");
            }

            // ---------- 3. asked for an attack or a retreat ----------

            private const string A180 = "you are the attacker, and for 180 s there was no attack: attack, or retreat", CauseC = "still no attack and no retreat: if this answer brings neither, the game's own AI takes your army over",
                                 Neither1 = "you are the attacker, and this was neither an attack nor a retreat. In 60 s you are asked again; if that answer brings neither, the game's own AI takes your army over";
            private static string UsedUp(int n) => "you have waited " + n + " times since your last attack, and that is all there is; ";
            private const string NoWait = "a wait needs \"for\" and \"seconds\"; ";

            private static string Look(BattleAsking a, double t, BattleStanding s = BattleStanding.Idle, bool quiet = false, double idleFor = 180) => a.Look(t, s, quiet, idleFor);
            private static BattleWaits W(double seconds = 120, string what = "the new men") => new BattleWaits { For = what, Seconds = seconds };
            /// <summary>The first cause between two times, looked for twice a second, and when it came.</summary>
            private static (string Cause, double At) Next(BattleAsking a, double from, double to, BattleStanding s = BattleStanding.Idle) { for (double t = from; t <= to + 1e-9; t += 0.5) if (Look(a, t, s) is string c) return (c, t); return (null, -1); }
            private static BattleAsking New(bool retreat = true) => new BattleAsking(retreat, 180, 2);   // three minutes and two waits, as it was until Jan 1, 2027: what follows is worked out with these
            /// <summary>One that has been asked at 200 s.</summary>
            private static BattleAsking Asking(bool retreat = true) { BattleAsking a = New(retreat); Look(a, 200); return a; }

            public void Asked()
            {
                BattleAsking a = New();
                Check(Look(a, 100, BattleStanding.Stands) == null && Look(a, 101, BattleStanding.Fights) == null && Look(a, 102, BattleStanding.Moves) == null, "battle-attack.asked: it stands for less than the set time, fights or moves: nothing is asked");
                string c = Look(a, 200);
                Check(c == A180, "battle-attack.asked: it stands idle: it is asked for an attack or a retreat, and told for how long there was none (" + Q(c) + ")");
                Check(Next(a, 200.5, 600).Cause == null, "contract 3: once: until it answers the cause doesn't come again");
                a = New();
                c = Look(a, 612, idleFor: 412);
                Check(c == A180.Replace("180", "412"), "contract 3: with the seconds of the case (" + Q(c) + ")");
                c = Look(New(), 612, idleFor: 181.25);
                Check(c == A180.Replace("180", "181"), "contract 3: in whole seconds (" + Q(c) + ")");
            }

            public void Acts()
            {
                foreach (BattleActs acts in new[] { BattleActs.Attacks, BattleActs.Retreats })
                {
                    BattleAsking a = Asking();
                    BattleAsked got = a.Answered(210, acts, null, true);
                    Check(got == BattleAsked.Acts && a.Told == null && a.Waited == 0, "battle-attack.acts: asked, it " + (acts == BattleActs.Attacks ? "attacks" : "retreats") + ": that is what was asked for (" + got + ", " + Q(a.Told) + ")");
                    Check(Next(a, 210.5, 400, BattleStanding.Moves).Cause == null && Next(a, 400, 700, BattleStanding.Stands).Cause == null, "contract 3: nothing more is asked while it isn't idle");
                    string c = Look(a, 701);
                    Check(c == A180, "contract 3: when it is idle again it is asked from the beginning (" + Q(c) + ")");
                }
                BattleAsking b = Asking();
                BattleAsked w = b.Answered(210, BattleActs.Attacks, W(), true);
                Check(w == BattleAsked.Acts && b.Waited == 0, "battle-attack.acts: it attacks and says that it waits as well: it acts, and no wait is used up (" + w + ", " + b.Waited + ")");
            }

            public void MayWait()
            {
                BattleAsking a = Asking();
                BattleAsked got = a.Answered(210, BattleActs.Neither, W(120), true);
                Check(got == BattleAsked.Waits && a.Waited == 1 && a.Told == null, "battle-attack.may-wait: it says what it waits for and for how long: it may (" + got + ", " + a.Waited + ", " + Q(a.Told) + ")");
                var (cause, at) = Next(a, 210.25, 900);
                Check(cause == "your wait is over (\"the new men\"): attack, or retreat" && About(at, 330, 0.5), "battle-attack.may-wait: until then it isn't asked, and when its time is up it is woken with what it waited for (" + Q(cause) + " at " + N(at) + " s)");
                Check(Next(a, at + 0.5, at + 400).Cause == null, "contract 3: once");
                got = a.Answered(at + 10, BattleActs.Neither, W(30, "the ram"), true);
                Check(got == BattleAsked.Waits && a.Waited == 2, "battle-attack.waits-most: a second wait is allowed (" + got + ", " + a.Waited + ")");
                (cause, at) = Next(a, at + 10.25, at + 900);
                Check(cause == "your wait is over (\"the ram\"): attack, or retreat", "contract 3: with its own words again (" + Q(cause) + ")");
            }

            public void WaitsTooLong()
            {
                BattleAsking a = Asking();
                BattleAsked got = a.Answered(210, BattleActs.Neither, W(900), true);
                Check(got == BattleAsked.Waits && a.Told == "you may wait 180 s at most: you are asked again then", "battle-attack.wait-most: it wants to wait a quarter of an hour: it may for three minutes, and is told so (" + got + ", " + Q(a.Told) + ")");
                double at = Next(a, 210.25, 2000).At;
                Check(About(at, 390, 0.5), "battle-attack.wait-most: and is asked again after them (" + N(at) + " s)");
                a = Asking();
                a.Answered(210, BattleActs.Neither, W(180), true);
                Check(a.Told == null, "battle-attack.wait-most: three minutes to the second are allowed without a word (" + Q(a.Told) + ")");
                a = new BattleAsking(true, 45, 2, 60);
                Look(a, 200);
                a.Answered(210, BattleActs.Neither, W(46), true);
                Check(a.Told == "you may wait 45 s at most: you are asked again then" && About(Next(a, 210.25, 900).At, 255, 0.5), "battle-attack.wait-most: set to 45 s, that counts (" + Q(a.Told) + ")");
            }

            /// <summary>Asked, and then two waits: used up. Gives the time of the third question.</summary>
            private static double TwoWaits(BattleAsking a)
            {
                double t = 210;
                for (int i = 0; i < 2; i++) { a.Answered(t, BattleActs.Neither, W(60), true); t = Next(a, t + 0.25, t + 400).At + 10; }
                return t;
            }

            public void WaitsUsedUp()
            {
                BattleAsking a = Asking();
                double t = TwoWaits(a);
                BattleAsked got = a.Answered(t, BattleActs.Neither, W(60), true);
                Check(got == BattleAsked.ToldAgain && a.Told == UsedUp(2) + Neither1 && a.Waited == 2, "battle-attack.waits-most: a third wait isn't allowed: it is told so, and what follows (" + got + ", " + Q(a.Told) + ", " + a.Waited + ")");
                var (cause, at) = Next(a, t + 0.25, t + 900);
                Check(cause == CauseC && About(at, t + 60, 0.5), "battle-attack.asks-again: a minute later it is asked a last time (" + Q(cause) + ", " + N(at - t) + " s later)");
                // an attack gives them back
                a = Asking();
                t = TwoWaits(a);
                a.Answered(t, BattleActs.Attacks, null, true);
                Check(a.Waited == 2, "contract 3: an answer that attacks leaves the count as it is (" + a.Waited + ")");
                Look(a, t + 5, BattleStanding.Fights);
                Check(a.Waited == 0, "battle-attack.count-anew: the attack itself begins it anew (" + a.Waited + ")");
                Look(a, t + 300);
                got = a.Answered(t + 310, BattleActs.Neither, W(60), true);
                Check(got == BattleAsked.Waits && a.Waited == 1, "battle-attack.count-anew: so it may wait again (" + got + ")");
                // nothing else does
                a = Asking();
                t = TwoWaits(a);
                foreach (BattleStanding s in new[] { BattleStanding.Moves, BattleStanding.Stands, BattleStanding.Idle }) { Look(a, t += 5, s); Check(a.Waited == 2, "battle-attack.count-anew: that it " + (s == BattleStanding.Moves ? "marches nearer" : s == BattleStanding.Stands ? "stands for a while, or had nobody on the field" : "is idle") + " gives none back (" + a.Waited + ")"); }
                Look(a, t += 5, BattleStanding.Idle, true);
                Check(a.Waited == 2, "contract 3: nor does a time in which nothing may be asked (" + a.Waited + ")");
            }

            public void MarchIsAWait()
            {
                BattleAsking a = Asking();
                BattleAsked got = a.Answered(210, BattleActs.Marches, null, true);
                Check(got == BattleAsked.Marches && a.Waited == 1 && a.Told == null, "battle-attack.march-is-wait: asked, it only marches nearer: it may, and that uses up a wait (" + got + ", " + a.Waited + ", " + Q(a.Told) + ")");
                Check(Next(a, 210.5, 260, BattleStanding.Moves).Cause == null, "battle-attack.no-asking: while it marches nothing is asked");
                Check(Look(a, 261) == A180, "contract 3: when it stands idle again it is asked again");
                got = a.Answered(265, BattleActs.Marches, W(60), true);
                Check(got == BattleAsked.Waits && a.Waited == 2, "contract 3: it marches nearer and waits as it may: a wait, and one is used up, not two (" + got + ", " + a.Waited + ")");
                double t = Next(a, 265.25, 900).At + 5;
                got = a.Answered(t, BattleActs.Marches, null, true);
                Check(got == BattleAsked.ToldAgain && a.Told == UsedUp(2) + Neither1 && a.Waited == 2, "battle-attack.march-is-wait: none is left: it counts as an answer that brought neither, and it is told why (" + got + ", " + Q(a.Told) + ")");
            }

            /// <summary>Twenty metres forward and back again: it comes to an end.</summary>
            public void ToAndFro()
            {
                BattleAsking a = New(); double t = 200; int asked = 0; var went = new List<string>();
                BattleAsked got = BattleAsked.NotAsked;
                for (int i = 0; i < 40 && got != BattleAsked.HandOver; i++)
                {
                    double at = Next(a, t, t + 1000).At;
                    if (at < 0) break;
                    asked++;
                    got = a.Answered(at + 10, BattleActs.Marches, null, true);
                    went.Add(got.ToString());
                    for (t = at + 10.5; t < at + 40; t += 0.5) Look(a, t, BattleStanding.Moves);
                }
                Check(got == BattleAsked.HandOver && asked == 4, "battle-attack.march-is-wait: it answers each question with a march nearer and nothing else: two are allowed, at the third it is told, and after the fourth the game's AI takes over (" + string.Join(", ", went) + ")");
            }

            public void ToldAgain()
            {
                BattleAsking a = Asking();
                BattleAsked got = a.Answered(210, BattleActs.Neither, null, true);
                Check(got == BattleAsked.ToldAgain && a.Told == Neither1 && a.Waited == 0, "battle-attack.told-again: asked, it neither attacks nor retreats, and doesn't wait: it is told so, and what follows (" + got + ", " + Q(a.Told) + ")");
                foreach (var (what, w) in new[] { ("without what for", W(60, null)), ("with an empty word for it", W(60, "")), ("without the seconds", W(0)), ("with fewer than none", W(-5)) })
                {
                    BattleAsking b = Asking();
                    got = b.Answered(210, BattleActs.Neither, w, true);
                    Check(got == BattleAsked.ToldAgain && b.Told == NoWait + Neither1 && b.Waited == 0, "battle-attack.may-wait: a wait " + what + " is none, and it is told what one needs (" + got + ", " + Q(b.Told) + ")");
                }
                var (cause, at) = Next(a, 210.25, 900);
                Check(cause == CauseC && About(at, 270, 0.5), "battle-attack.asks-again: a minute after that answer it is asked again, with what follows (" + Q(cause) + " at " + N(at) + " s)");
                Check(Next(a, at + 0.5, at + 400).Cause == null, "contract 3: once");
                a = new BattleAsking(true, 180, 2, 25);
                Look(a, 200);
                a.Answered(210, BattleActs.Neither, null, true);
                Check(a.Told == Neither1.Replace("60 s", "25 s") && About(Next(a, 210.25, 900).At, 235, 0.5), "battle-attack.asks-again: set to 25 s, that counts (" + Q(a.Told) + ")");
            }

            /// <summary>Asked the last time.</summary>
            private static (BattleAsking A, double T) LastTime(bool retreat = true) { BattleAsking a = Asking(retreat); a.Answered(210, BattleActs.Neither, null, true); return (a, Next(a, 210.25, 900).At); }

            public void HandsOver()
            {
                foreach (var (what, acts, w) in new (string, BattleActs, BattleWaits)[] { ("neither attacks nor retreats", BattleActs.Neither, null), ("wants to wait", BattleActs.Neither, W()), ("only marches nearer", BattleActs.Marches, null), ("marches nearer and wants to wait", BattleActs.Marches, W()) })
                {
                    var (a, t) = LastTime();
                    BattleAsked got = a.Answered(t + 10, acts, w, true);
                    Check(got == BattleAsked.HandOver, "battle-attack.handed-over: asked the last time, it " + what + ": the game's AI takes the army over, though it has waits left (" + got + ")");
                }
                foreach (BattleActs acts in new[] { BattleActs.Attacks, BattleActs.Retreats })
                {
                    var (a, t) = LastTime();
                    BattleAsked got = a.Answered(t + 10, acts, null, true);
                    Check(got == BattleAsked.Acts && a.Told == null, "battle-attack.handed-over: asked the last time, it " + (acts == BattleActs.Attacks ? "attacks" : "retreats") + ": it goes on leading (" + got + ")");
                    Check(Look(a, t + 300) == A180, "contract 3: and is asked from the beginning when it is idle again");
                }
            }

            public void PutOff()
            {
                // told again, and it marches: the last question waits until it stands idle
                BattleAsking a = Asking();
                a.Answered(210, BattleActs.Neither, null, true);
                Check(Next(a, 211, 500, BattleStanding.Moves).Cause == null, "battle-attack.put-off: it was told that it is asked again, and marches nearer: nothing is asked meanwhile");
                string c = Look(a, 500.5);
                Check(c == CauseC, "battle-attack.put-off: but it isn't closed: as it stands idle again the last question comes at once (" + Q(c) + ")");
                // the last question is out, and it marches before it answers
                var (b, t) = LastTime();
                Next(b, t + 0.5, t + 30, BattleStanding.Moves);
                Check(b.Answered(t + 31, BattleActs.Marches, null, true) == BattleAsked.HandOver, "battle-attack.put-off: the last question is out, and the army marches nearer before the answer comes: that doesn't close it");
                // a wait runs, and it marches
                a = Asking();
                a.Answered(210, BattleActs.Neither, W(60), true);
                Check(Next(a, 211, 400, BattleStanding.Moves).Cause == null, "battle-attack.put-off: its wait runs out while it marches nearer: nothing is asked");
                c = Look(a, 400.5);
                Check(c == "your wait is over (\"the new men\"): attack, or retreat", "battle-attack.put-off: and as it stands idle again it is (" + Q(c) + ")");
            }

            public void Closed()
            {
                foreach (var (what, wait) in new[] { ("after its answer that brought neither", false), ("during a wait", true) })
                {
                    BattleAsking a = Asking();
                    a.Answered(210, BattleActs.Neither, wait ? W(60) : null, true);
                    Look(a, 220, BattleStanding.Fights);
                    var (cause, at) = Next(a, 221, 500);
                    Check(cause == A180 && About(at, 221, 0.1) && a.Waited == 0, "battle-attack.put-off: " + what + " it fights: what was asked is closed; idle again it is asked from the beginning, and has all its waits (" + Q(cause) + ", " + a.Waited + ")");
                }
                // the answer comes after the fight has closed the question
                foreach (var (what, acts, w, want) in new (string, BattleActs, BattleWaits, BattleAsked)[] { ("brings neither", BattleActs.Neither, null, BattleAsked.NotAsked), ("waits", BattleActs.Neither, W(), BattleAsked.NotAsked), ("only marches nearer", BattleActs.Marches, null, BattleAsked.NotAsked), ("attacks", BattleActs.Attacks, null, BattleAsked.Acts) })
                {
                    BattleAsking a = Asking();
                    Look(a, 205, BattleStanding.Fights);
                    BattleAsked got = a.Answered(210, acts, w, true);
                    Check(got == want && a.Told == null && a.Waited == 0 && Next(a, 211, 500, BattleStanding.Stands).Cause == null, "battle-attack.put-off: a fight has closed the question before the answer came, and it " + what + ": nothing follows (" + got + ", " + Q(a.Told) + ", " + a.Waited + ")");
                    var (b, t) = LastTime();
                    Look(b, t + 2, BattleStanding.Fights);
                    got = b.Answered(t + 5, acts, w, true);
                    Check(got == want, "battle-attack.put-off: the same with the last question: the army isn't taken from it (" + got + ")");
                }
            }

            public void Quiet()
            {
                BattleAsking a = New();
                Check(Enumerable.Range(0, 200).All(k => Look(a, 200 + k, BattleStanding.Idle, true) == null), "battle-attack.no-asking: the game's AI leads, a full retreat stands or the battle is decided: nothing is asked, however long it stands");
                Check(Look(a, 401) == A180, "contract 3: when that is over it is");
                a = Asking();
                a.Answered(210, BattleActs.Neither, null, true);
                Look(a, 215, BattleStanding.Idle, true);
                Check(Look(a, 216) == A180, "contract 3: and what was asked before is closed: it is asked from the beginning");
                a = Asking();
                a.Answered(210, BattleActs.Neither, null, true);
                Look(a, 215, BattleStanding.Stands);
                Check(Next(a, 216, 500, BattleStanding.Stands).Cause == null && Look(a, 501) == A180, "contract 3: so it is when it no longer is idle, for new men stand there in place of the old ones");
            }

            public void Unasked()
            {
                BattleAsking a = New();
                foreach (BattleActs acts in new[] { BattleActs.Neither, BattleActs.Marches })
                {
                    BattleAsked got = a.Answered(100, acts, acts == BattleActs.Neither ? W() : null, false);
                    Check(got == BattleAsked.NotAsked && a.Waited == 0 && a.Told == null, "battle-attack.march-is-wait: an answer that wasn't asked for it " + (acts == BattleActs.Neither ? "waits" : "marches nearer") + ": nothing is used up, and nothing follows (" + got + ", " + a.Waited + ")");
                }
                // during a wait its other answers aren't weighed
                a = Asking();
                a.Answered(210, BattleActs.Neither, W(120), true);
                bool none = true;
                foreach (double t in new[] { 220d, 250, 300 }) none &= a.Answered(t, BattleActs.Neither, null, false) == BattleAsked.NotAsked && a.Told == null;
                var (cause, at) = Next(a, 301, 900);
                Check(none && a.Waited == 1 && cause != null && About(at, 330, 0.5), "battle-attack.may-wait: while it waits its other answers aren't weighed, and the wait runs on (" + a.Waited + ", " + Q(cause) + " at " + N(at) + " s)");
                a = Asking();
                a.Answered(210, BattleActs.Neither, W(120), true);
                BattleAsked early = a.Answered(250, BattleActs.Attacks, null, false);
                Check(early == BattleAsked.Acts && Next(a, 251, 380, BattleStanding.Moves).Cause == null && Look(a, 381) == A180, "contract 3: but one that attacks closes what was asked, the wait too (" + early + ")");
            }

            public void Unheard()
            {
                BattleAsking a = Asking();
                a.Unheard();
                Check(Look(a, 230) == A180 && Look(a, 231) == null, "contract 3: the answer never came: the same cause comes once more, and once");
                var (b, t) = LastTime();
                b.Unheard();
                string c = Look(b, t + 30);
                Check(c == CauseC, "contract 3: the last question too, and it stays the last (" + Q(c) + ")");
                a = Asking();
                a.Answered(210, BattleActs.Neither, W(60, "the ram"), true);
                double at = Next(a, 210.25, 900).At;
                a.Unheard();
                c = Look(a, at + 30);
                Check(c == "your wait is over (\"the ram\"): attack, or retreat" && a.Waited == 1, "contract 3: and that a wait is over, with what it waited for (" + Q(c) + ", " + a.Waited + ")");
            }

            public void WithoutRetreat()
            {
                BattleAsking a = New(false);
                string c = Look(a, 200);
                Check(c == "you are the attacker, and for 180 s there was no attack: attack", "battle-attack.asked: where it has no retreat it is asked only for an attack (" + Q(c) + ")");
                a.Answered(210, BattleActs.Neither, W(60), true);
                double at = Next(a, 210.25, 900).At;
                a.Unheard();
                c = Look(a, at + 1);
                Check(c == "your wait is over (\"the new men\"): attack", "battle-attack.asked: also when its wait is over (" + Q(c) + ")");
                a.Answered(at + 10, BattleActs.Neither, null, true);
                Check(a.Told == "you are the attacker, and this was no attack. In 60 s you are asked again; if that answer brings none, the game's own AI takes your army over", "battle-attack.told-again: and it is told so without a word of a retreat (" + Q(a.Told) + ")");
                c = Next(a, at + 10.25, at + 900).Cause;
                Check(c == "still no attack: if this answer brings none, the game's own AI takes your army over", "battle-attack.told-again: and in the last question (" + Q(c) + ")");
            }

            public void NoWaits()
            {
                var a = new BattleAsking(true, 180, 0, 60);
                Look(a, 200);
                BattleAsked got = a.Answered(210, BattleActs.Neither, W(), true);
                Check(got == BattleAsked.ToldAgain && a.Told == UsedUp(0) + Neither1, "battle-attack.waits-most: set to none, there is none (" + got + ", " + Q(a.Told) + ")");
                a = new BattleAsking(true, 180, 0, 60);
                Look(a, 200);
                Check(a.Answered(210, BattleActs.Marches, null, true) == BattleAsked.ToldAgain, "battle-attack.waits-most: and a march nearer isn't enough either");
                a = new BattleAsking(true, 180, 5, 60);
                double t = 200; Look(a, t); int waits = 0;
                while (a.Answered(t + 1, BattleActs.Neither, W(30), true) == BattleAsked.Waits && waits < 20) { waits++; t = Next(a, t + 1.25, t + 400).At; }
                Check(waits == 5, "battle-attack.waits-most: set to five, there are five (" + waits + ")");
            }

            // ---------- by chance, beside a plain account of the table ----------

            private sealed class Account
            {
                private enum At { Nothing, Out, Waits, Again }
                private At _at; private bool _last, _again; private double _due; private string _cause;
                public int Waited; public string Kind;
                public string Look(double t, BattleStanding s, bool quiet)
                {
                    if (quiet) { Close(); return null; }
                    if (s == BattleStanding.Fights) { Close(); Waited = 0; return null; }
                    if (s == BattleStanding.Stands) { Close(); return null; }
                    if (s == BattleStanding.Moves) return null;
                    if (_at == At.Out && _again) { _again = false; return _cause; }
                    if (_at == At.Nothing) return Out("A", false);
                    if (_at == At.Waits && t >= _due) return Out("B", false);
                    if (_at == At.Again && t >= _due) return Out("C", true);
                    return null;
                }
                private string Out(string cause, bool last) { _at = At.Out; _last = last; _again = false; return _cause = cause; }
                private void Close() { _at = At.Nothing; _last = false; _again = false; }
                public bool IsOut => _at == At.Out && !_again;
                public void Unheard() { if (_at == At.Out) _again = true; }
                public BattleAsked Answered(double t, BattleActs acts, BattleWaits w, bool asked, int most)
                {
                    if (acts == BattleActs.Attacks || acts == BattleActs.Retreats) { Close(); return BattleAsked.Acts; }
                    if (!asked || _at != At.Out) return BattleAsked.NotAsked;
                    if (_last) { Close(); return BattleAsked.HandOver; }
                    bool waits = w != null && !string.IsNullOrEmpty(w.For) && w.Seconds > 0;
                    if (waits && Waited < most) { Waited++; _at = At.Waits; _due = t + Math.Min(180, w.Seconds); return BattleAsked.Waits; }
                    if (acts == BattleActs.Marches && Waited < most) { Waited++; Close(); return BattleAsked.Marches; }
                    _at = At.Again; _due = t + 60;
                    return BattleAsked.ToldAgain;
                }
            }

            public void AskedByChance()
            {
                var rnd = new Random(1230); int wrong = 0, causes = 0; string first = null; var seen = new Dictionary<BattleAsked, int>();
                for (int k = 0; k < 1500; k++)
                {
                    int most = rnd.Next(4); var a = new BattleAsking(true, 180, most); var b = new Account(); var s = BattleStanding.Idle; bool quiet = false; double answer = -1; var log = new List<string>();
                    for (double t = 180; t < 1500; t += 0.5)
                    {
                        if (rnd.Next(90) == 0) s = (BattleStanding)rnd.Next(4); else if (rnd.Next(30) == 0) s = BattleStanding.Idle;
                        quiet = quiet ? rnd.Next(20) != 0 : rnd.Next(700) == 0;
                        if (quiet && s == BattleStanding.Fights) s = BattleStanding.Idle;   // which of the two comes first isn't settled
                        string want = b.Look(t, s, quiet), got = a.Look(t, s, quiet, 200);
                        string kind = got == null ? null : got.StartsWith("you are the attacker") ? "A" : got.StartsWith("your wait is over") ? "B" : got.StartsWith("still no attack") ? "C" : "?";
                        if (got != null) { causes++; answer = t + rnd.Next(2, 60) + 0.25; log.Add(N(t) + " " + kind); }
                        bool right = kind == want && a.Waited == b.Waited;
                        if (right && answer > 0 && t + 0.5 > answer)
                        {
                            if (b.IsOut && rnd.Next(12) == 0) { a.Unheard(); b.Unheard(); log.Add(N(t) + " unheard"); }
                            else
                            {
                                BattleActs acts = (BattleActs)new[] { 0, 0, 0, 1, 1, 2, 3 }[rnd.Next(7)]; BattleWaits w = rnd.Next(2) == 0 ? null : W(rnd.Next(5) == 0 ? 0 : rnd.Next(10, 400), rnd.Next(6) == 0 ? "" : "the new men");
                                BattleAsked x = b.Answered(answer, acts, w, true, most), y = a.Answered(answer, acts, w, true);
                                log.Add(N(answer) + " " + acts + (w == null ? "" : " waits " + N(w.Seconds)) + ": " + y);
                                seen[x] = seen.TryGetValue(x, out int n) ? n + 1 : 1;
                                right = x == y && a.Waited == b.Waited && (a.Told != null) == (x == BattleAsked.ToldAgain || x == BattleAsked.Waits && w.Seconds > 180 || x == BattleAsked.HandOver && a.Told != null);
                                if (y == BattleAsked.HandOver) break;
                            }
                            answer = -1;
                        }
                        else if (right && answer < 0 && rnd.Next(200) == 0)
                        {
                            BattleActs acts = (BattleActs)rnd.Next(4);
                            BattleAsked x = b.Answered(t + 0.25, acts, null, false, most), y = a.Answered(t + 0.25, acts, null, false);
                            log.Add(N(t) + " unasked " + acts + ": " + y);
                            right = x == y && a.Waited == b.Waited;
                        }
                        if (right) continue;
                        wrong++; first = first ?? "battle " + k + ", " + N(t) + " s, " + s + ": cause " + (kind ?? "none") + " and not " + (want ?? "none") + ", " + a.Waited + " waits and not " + b.Waited + "; before: " + string.Join("; ", log.Skip(Math.Max(0, log.Count - 6)));
                        break;
                    }
                }
                Check(wrong == 0 && causes > 3000 && seen.Count == 6, "contract 3: fifteen hundred battles by chance, " + causes + " questions: asked, told and handed over as the contract's table has it (" + wrong + " otherwise" + (first == null ? "" : ", first " + first) + "; " + string.Join(", ", seen.OrderBy(x => x.Key).Select(x => x.Key + " " + x.Value)) + ")");
            }

            /// <summary>My battle at the bridge on Dec 30, as it went: it gathers, attacks after half an hour, is thrown back, and waits behind its crest for me to come.</summary>
            public void TheBridge()
            {
                var idle = new BattleIdle(); var asks = new BattleAsking(true);
                const int its = 5700, mine = 3692; int lost = 0; double asked = -1, over = -1; int questions = 0;
                for (double t = 0; t < 900 && over < 0; t += 0.5)
                {
                    bool attack = t < 180;   // everything over the bridge, and broken off after three minutes
                    if (attack && t % 1.5 == 0) lost++;
                    BattleStanding s = idle.Look(t, its, attack ? 4000 : 0, 0, 0, mine, lost);
                    if (asks.Look(t, s, false, idle.For) == null) continue;
                    questions++;
                    if (asked < 0) asked = t;
                    if (asks.Answered(t + 0.1, BattleActs.Neither, new BattleWaits { For = "them to climb up", Seconds = 180 }, true) == BattleAsked.HandOver) over = t;
                }
                Check(asked >= 235 && asked <= 245 && over > 0 && over <= 180 + 60 + 60 + 60 + 5, "battle-attack.or-retreat: my battle at the bridge once more, with the numbers as they come: thrown back after three minutes, it is asked a minute later, may wait once, and can't stand behind its crest for good (asked after " + N(asked) + " s, " + questions + " questions, the game's AI after " + N(over) + " s)");
            }

            /// <summary>The numbers as they come, since Jan 1, 2027: a minute, one wait, a minute. The same wherever they stand.</summary>
            public void AsItComes()
            {
                var i = new BattleIdle();
                See(i, 10);
                BattleStanding before = Stands(i, 10, 69.5), after = Stands(i, 69.5, 70);
                Check(before == BattleStanding.Stands && after == BattleStanding.Idle, "battle-attack.idle-after: as it comes it is idle with the first minute without an attack, and not before (" + before + ", " + after + ")");
                var a = new BattleAsking(true);
                string cause = a.Look(60, BattleStanding.Idle, false, 60);
                Check(cause == "you are the attacker, and for 60 s there was no attack: attack, or retreat", "contract battle-attack 3: and it is asked, with that number (" + Q(cause) + ")");
                BattleAsked got = a.Answered(65, BattleActs.Neither, new BattleWaits { For = "the new men", Seconds = 120 }, true);
                Check(got == BattleAsked.Waits && a.Told == "you may wait 60 s at most: you are asked again then" && a.Waited == 1, "battle-attack.wait-most: as it comes a wait lasts a minute at most (" + got + ", " + Q(a.Told) + ")");
                string again = null; double at = -1;
                for (double t = 65.5; t < 300 && again == null; t += 0.5) { again = a.Look(t, BattleStanding.Idle, false, t); at = t; }
                Check(again != null && About(at, 125), "battle-attack.may-wait: and then it is asked again (" + N(at) + " s, " + Q(again) + ")");
                got = a.Answered(at + 1, BattleActs.Neither, new BattleWaits { For = "the new men", Seconds = 30 }, true);
                Check(got == BattleAsked.ToldAgain && a.Waited == 1, "battle-attack.waits-most: as it comes there is one wait between two attacks; a second isn't allowed (" + got + ", " + a.Waited + ")");
                JObject n = JObject.FromObject(new BattleAbout { Attack = new BattleAttackNumbers() }, Newtonsoft.Json.JsonSerializer.Create(new Newtonsoft.Json.JsonSerializerSettings { ContractResolver = new Newtonsoft.Json.Serialization.DefaultContractResolver { NamingStrategy = new Newtonsoft.Json.Serialization.SnakeCaseNamingStrategy() } }))["attack"] as JObject;
                var want = new Dictionary<string, double> { ["idle_after"] = 60, ["idle_losses"] = 2, ["enough_men"] = 25, ["retreat_men"] = 75, ["nearer"] = 20, ["wait_most"] = 60, ["waits_most"] = 1, ["asks_again"] = 60 };
                string[] others = want.Where(w => n?[w.Key] == null || (double)n[w.Key] != w.Value).Select(w => w.Key + " " + (n?[w.Key] ?? "missing")).ToArray();
                Check(others.Length == 0, "contract battle-attack 6: the numbers the battle room is told are the same as they come (" + (others.Length == 0 ? "all eight" : string.Join(", ", others)) + ")");
            }

            // ---------- 4. the answer ----------

            private static BattleAnswer Read(string json) => BattleAnswers.Read(json.Replace('\'', '"'));

            public void TheAnswer()
            {
                const string order = "'orders': [{'formation': 'infantry', 'do': 'stop', 'why': 'hold'}]";
                BattleAnswer a = Read("{'wake': 5, " + order + ", 'waits': {'for': 'the new men', 'seconds': 120}}");
                Check(a.Waits != null && a.Waits.For == "the new men" && a.Waits.Seconds == 120 && a.Orders.Count == 1 && a.Faults.Count == 0, "contract 4: a wait beside an order: both are read (" + Q(a.Waits?.For) + ", " + (a.Waits == null ? "none" : N(a.Waits.Seconds)) + "; " + a.Orders.Count + " orders; " + string.Join("; ", a.Faults) + ")");
                a = Read("{'wake': 5, 'waits': {'for': 'the ram', 'seconds': 45.5}}");
                Check(a.Waits?.For == "the ram" && a.Waits.Seconds == 45.5 && !a.Leads && a.Faults.Count == 0, "contract 4: alone it is read too, and such an answer isn't one that leads (" + a.Leads + "; " + string.Join("; ", a.Faults) + ")");
                a = Read("{'wake': 5, " + order + "}");
                Check(a.Waits == null && a.Faults.Count == 0, "contract 4: without one there is none");
                a = Read("{'wake': 5, 'waits': {'for': 'the ram', 'seconds': '90'}}");
                Check(a.Waits?.Seconds == 90, "contract battle-talk: a number given as text counts as that number (" + (a.Waits == null ? "none" : N(a.Waits.Seconds)) + ")");
                a = Read("{'wake': 5, 'waits': null, " + order + "}");
                Check(a.Waits == null && a.Orders.Count == 1, "contract 4: null is none");
                foreach (var (what, bad) in new[] { ("a word", "'a while'"), ("a number", "120"), ("a list", "[1, 2]"), ("seconds that are no number", "{'for': 'the ram', 'seconds': 'soon'}") })
                {
                    a = Read("{'wake': 5, 'waits': " + bad + ", " + order + "}");
                    bool valid = a.Waits != null && !string.IsNullOrEmpty(a.Waits.For) && a.Waits.Seconds > 0;
                    Check(!valid && a.Faults.Count > 0 && a.Orders.Count == 1, "contract 4: " + what + " in its place is a fault like any other, and the rest counts (" + a.Orders.Count + " orders; " + string.Join("; ", a.Faults) + ")");
                }
                foreach (var (what, bad) in new[] { ("without what for", "{'seconds': 60}"), ("without the seconds", "{'for': 'the ram'}"), ("an empty one", "{}") })
                {
                    a = Read("{'wake': 5, 'waits': " + bad + ", " + order + "}");
                    var asks = Asking();
                    Check(a.Orders.Count == 1 && asks.Answered(210, BattleActs.Neither, a.Waits, true) == BattleAsked.ToldAgain, "battle-attack.may-wait: a wait " + what + " is read as none that is allowed, and the rest counts (" + string.Join("; ", a.Faults) + ")");
                }
            }

            // ---------- 5. what it is told ----------

            private const string Begins = "You are the attacker: your side came to fight, and the other side needn't come to you. Waiting takes no field.", OrRetreat = " You attack and try to take the field, or you retreat.", OnlyAttack = " You attack and try to take the field.";

            public void WhatItIsTold()
            {
                foreach (var (what, kind, siege) in new[] { ("a field battle", Field, false), ("at a village", Village, false), ("at my siege camp", Camp, false), ("a garrison comes out", Sally, false), ("it storms a castle or town", Storm, true) })
                {
                    bool may = BattleRetreat.Not(kind, "attacker", siege) == null;
                    string got = BattleRetreat.Means(kind, "attacker", siege), without = BattleRetreat.Means(kind, "attacker", siege, attack: false), begin = Begins + (may ? OrRetreat : OnlyAttack) + " ";
                    Check(got != null && got.StartsWith(begin, StringComparison.Ordinal), "battle-attack.told: " + what + ": it is told that it is the attacker, that I needn't come, and what it does (" + Q(got?.Substring(0, Math.Min(got.Length, begin.Length + 30))) + ")");
                    Check(got == begin + without && !without.Contains("attacker"), "contract 5: " + what + ": with battle_attack off these sentences are left out, and the others stay");
                    string defends = BattleRetreat.Means(kind, "defender", siege);
                    Check(!defends.Contains("You are the attacker") && defends == BattleRetreat.Means(kind, "defender", siege, attack: false), "battle-attack.told: " + what + ", and it defends: nothing of it (" + Q(defends.Split('.')[0]) + ")");
                }
                // where a check allows a retreat in the open
                foreach (string kind in new[] { Field, Village, Camp })
                {
                    string got = BattleRetreat.Means(kind, "attacker", false, true), without = BattleRetreat.Means(kind, "attacker", false, true, false);
                    Check(BattleRetreat.Not(kind, "attacker", false, true) == null && got == Begins + OrRetreat + " " + without, "battle-retreat.lies-still: " + kind + ", and a check allows a retreat: it is told that it attacks or retreats (" + Q(got?.Substring(0, Math.Min(got.Length, 190))) + ")");
                    string told = BattleRetreat.Means(kind, "attacker", false), off = BattleRetreat.Means(kind, "attacker", false, false, false);
                    Check(BattleRetreat.Not(kind, "attacker", false) == BattleRetreat.InTheOpen && told == Begins + OnlyAttack + " " + off && !told.Contains("you retreat") && off.Replace(" If the siege there is yours, it is over then.", "") == BattleRetreat.Means(kind, "defender", false).Replace(" Your siege is over then.", ""), "battle-retreat.every-battle: " + kind + ": as the game has it there is none, and it is told of a fight to the death (" + Q(told) + ")");
                }
                Check(BattleRetreat.Not(Storm, "attacker", true, true) == BattleRetreat.InAStorm && BattleRetreat.Not(Storm, "attacker", true) == BattleRetreat.InAStorm && BattleRetreat.Not(Storm, "defender", true, true) == BattleGarrison.NoRetreat && BattleRetreat.Not(Sally, "attacker", false, true) != null, "contract battle-retreat 1: in a storm and in a sally there is none either way");
                Check(BattleRetreat.Means(Storm, "attacker", true, true) == BattleRetreat.Means(Storm, "attacker", true), "contract battle-retreat 1: and what is told of a storm is the same");
            }

            // ---------- 6. the numbers ----------

            /// <summary>All that the settings hold, by its name: the contract doesn't name the fields, so each line of the file has to change one of them, and nothing else.</summary>
            private static Dictionary<string, string> All(BattleOptions o)
            {
                const BindingFlags any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                var all = new Dictionary<string, string>();
                foreach (FieldInfo f in typeof(BattleOptions).GetFields(any).Where(f => f.FieldType.IsPrimitive)) all[f.Name] = Convert.ToString(f.GetValue(o), CultureInfo.InvariantCulture);
                foreach (PropertyInfo p in typeof(BattleOptions).GetProperties(any).Where(p => p.PropertyType.IsPrimitive && p.CanRead && p.GetIndexParameters().Length == 0)) all[p.Name] = Convert.ToString(p.GetValue(o), CultureInfo.InvariantCulture);
                return all;
            }
            private static string Changed(params string[] lines)
            {
                Dictionary<string, string> was = All(BattleOptions.Read(new string[0])), now = All(BattleOptions.Read(lines));
                string[] names = now.Keys.Where(k => now[k] != was[k] && !k.Contains("k__BackingField")).ToArray();
                return names.Length == 0 ? "nothing" : string.Join(", ", names.Select(k => now[k]).Distinct());
            }

            public void TheSettings()
            {
                foreach (var (key, stands, low, high) in new[] { ("battle_attack_idle", 60, 60, 900), ("battle_attack_losses", 2, 1, 20), ("battle_attack_wait", 60, 30, 600), ("battle_attack_waits", 1, 0, 10), ("battle_retreat_rest", 12, 0, 72) })
                {
                    string rule = key == "battle_retreat_rest" ? "battle-retreat.rest" : "contract battle-attack 6";
                    bool Has(string got, double want) => got == N(want) || key.EndsWith("losses") && got == N(want / 100);
                    string lowest = Changed(key + " = " + low), highest = Changed(key + " = " + high), same = Changed(key + " = " + stands);
                    bool least = low == stands ? lowest == "nothing" : Has(lowest, low);   // the lowest is what it is as it comes: then nothing changes
                    Check(least && Has(highest, high) && same == "nothing", rule + ": " + key + " can be set from " + low + " to " + high + ", and is " + stands + " as it comes (" + lowest + "; " + highest + "; at " + stands + " " + same + " changes)");
                    string under = Changed(key + " = " + (low - 1)), over = Changed(key + " = " + (high + 1));
                    Check((Has(under, low) || under == "nothing") && (Has(over, high) || over == "nothing"), rule + ": " + key + ": nothing beyond that is taken (" + under + "; " + over + ")");
                }
                foreach (string key in new[] { "battle_attack" })
                    Check(Changed(key + " = off") == "False" && Changed(key + " = on") == "nothing", "contract: " + key + " is on as it comes, and can be switched off (" + Changed(key + " = off") + "; " + Changed(key + " = on") + ")");
                string written = BattleOptions.Read(new string[0]).Written();
                Check(new[] { "battle_attack", "battle_attack_idle", "battle_attack_losses", "battle_attack_wait", "battle_attack_waits", "battle_retreat_rest" }.All(k => Regex.IsMatch(written, "(?m)^\\s*" + k + "\\s*=")), "contract: the file as it is written has a line for each of the six");
                Check(!written.Contains("battle_retreat_open") && new[] { "on", "off" }.All(v => Changed("battle_retreat_open = " + v) == "nothing"), "battle-retreat.where-allowed: battle_retreat_open is gone: the file as it is written has no line for it, and one with it changes nothing (" + Changed("battle_retreat_open = on") + ", " + Changed("battle_retreat_open = off") + ")");
            }
        }
    }
}
