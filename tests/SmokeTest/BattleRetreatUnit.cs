using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using BannerlordAgents.Battle;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// The unit battle-retreat (ontology/contracts/battle-retreat.md) as far as it needs no game: in which battles the enemy's agent may retreat, what it is told that running and losing bring there, and a full retreat
        /// from the order that makes it one to its end. Written from the entries and the contract alone; each check begins with the id of the entry it tests, or with "contract" and its section.
        /// </summary>
        private static void BattleRetreatUnitTests()
        {
            CultureInfo was = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("de-DE");
                var bench = new BattleRetreatBenchPure();
                foreach (Action part in new Action[]
                {
                    bench.Where, bench.Capitals, bench.NotKnown, bench.WhatItBrings, bench.ToldOfAStorm, bench.OneOrder, bench.WhatFollows, bench.Written, bench.LikeTheGarrison,
                    bench.Becomes, bench.StandsOn, bench.CalledOff, bench.Anew, bench.Declares, bench.DeclaredWithoutOne, bench.Ends, bench.WhoCounts, bench.IsTold, bench.ToldAsWon, bench.StillToCome, bench.OddNumbers, bench.ByChance,
                    bench.DecidedDuringIt, bench.DecidedAsBefore
                })
                {
                    try { part(); }
                    catch (Exception e) { Check(false, "contract: nothing here throws, but " + part.Method.Name + " ended with " + e.GetType().Name + ": " + e.Message + " " + (e.StackTrace ?? "").Split('\n').FirstOrDefault()?.Trim()); }
                }
            }
            finally { CultureInfo.CurrentCulture = was; }
        }

        private sealed class BattleRetreatBenchPure
        {
            // ---------- where it is allowed ----------

            private const string Garrison = "a garrison fights to the end: there is no \"retreat\" here", Open = "this battle is fought to the end: there is no \"retreat\" here",
                                 InAStorm = "a storm of a castle or town is fought to the end: there is no \"retreat\" here",
                                 WithAGarrison = "the men of a besieged place fight on your side, and it falls when your side loses: there is no \"retreat\" here";
            private const string Storm = "storm of a castle or town", Field = "field battle", Village = "battle at a village", Sally = "sally from a besieged place", Camp = "battle at a siege camp";

            private const string LostStorm = "When it is lost, the fallen and those who panicked and ran are gone, the wounded are taken prisoner, and your lords are caught or get away without a party; the siege is over. Only when men of yours never came in does it go on, with them, the wounded and your lords.",
                                 Storms = "This battle is fought to the end: a storm has no \"retreat\", and the game's own AI gives it up neither. " + LostStorm;
            private const string MayInTheOpen = "Take the field, and it is yours: the beaten army is gone from the map, and its lords are caught or without a party. Here you may retreat. When your whole army has retreated, the battle is lost and the field is the other side's, with what you came for. Left to you on the map are the men who ran on a \"retreat\" and those who never came in, with their lords. Gone are the fallen, those who were knocked down, for they become prisoners, those who panic and run, about half of your food and goods, some gold and much of your men's courage, and the prisoners you had. A lord who was knocked down stays with his party while it has a healthy man left. When you lose without a retreat, your whole army is gone from the map: the men who fell, those who ran and those who never came in.";
            private const string Walls = "This battle is fought to the end: a garrison has no \"retreat\". When you lose it the place falls, and nobody of its garrison is left to your side, also not those who ran.";
            private const string OpenLost = "When you lose it, your whole army is gone from the map: the men who fell, those who ran and those who never came in. "
                                             + "Of your lords the wounded are caught, of the others about one in four; whoever gets away has no party any more.",
                                 InTheOpen = "This battle is fought to the end: there is no \"retreat\" here. " + OpenLost;
            private const string FallsWithIt = " Men of a besieged castle or town fight on your side, and it falls with this battle.", SiegeOver = " Your siege is over then.", EitherWay = " If the siege there is yours, it is over either way.", OverThen = " If the siege there is yours, it is over then.";

            private static string Q(string s) => s == null ? "nothing" : "\"" + s + "\"";

            public void Where()
            {
                string what1;
                foreach (var (what, kind, side, siege, want) in new[]
                {
                    ("it storms a castle or town: to the death", Storm, "attacker", true, InAStorm), ("its own walls are stormed: to the death", Storm, "defender", true, Garrison),
                    ("it attacks me in the open field, at a bridge or a ford: it may retreat", Field, "attacker", false, null), ("it attacks me at a village: it may retreat", Village, "attacker", false, null),
                    ("it comes at my siege camp from outside: it may retreat", Camp, "attacker", false, null),
                    ("I attack it in the open field: to the death", Field, "defender", false, Open), ("I attack it at a village: to the death", Village, "defender", false, Open),
                    ("I come at its siege camp from outside: to the death", Camp, "defender", false, Open), ("I come out of the place it besieges: to the death", Sally, "defender", false, Open)
                })
                {
                    string got = BattleRetreat.Not(kind, side, siege, true), now = BattleRetreat.Not(kind, side, siege), death = want ?? Open;
                    Check(now == death && BattleRetreat.Not(kind, side, siege, false) == death, "battle-retreat.every-battle: " + what.Split(':')[0] + ": to the death (" + Q(now) + ")");
                    what1 = "where a check allows a retreat: " + what;
                    Check(got == want, (want == InAStorm ? "battle-retreat.every-battle: " : "battle-retreat.lies-still: ") + what1 + " (" + Q(got) + ")");
                }
                string sally = BattleRetreat.Not(Sally, "attacker", false, true), sallyNow = BattleRetreat.Not(Sally, "attacker", false);
                Check(sallyNow == Open, "battle-retreat.every-battle: a garrison comes out against me, alone or beside an army that relieves it: to the death, like every battle in the open (" + Q(sallyNow) + ")");
                Check(sally == WithAGarrison, "battle-retreat.with-garrison: where a check allows a retreat: a garrison comes out against me, alone or beside an army that relieves it: no retreat for either, and the reason is the place that would fall (" + Q(sally) + ")");
                foreach (string kind in new[] { null, "", Storm, Field, "Something new" })
                    Check(new[] { true, false }.All(open => BattleRetreat.Not(kind, "attacker", true, open) == InAStorm && BattleRetreat.Not(kind, "defender", true, open) == Garrison), "contract 1: where a castle or town is stormed neither the word for the kind nor the switch for the open changes anything, " + Q(kind) + " (" + Q(BattleRetreat.Not(kind, "attacker", true)) + ", " + Q(BattleRetreat.Not(kind, "defender", true)) + ")");
                Check(BattleRetreat.InAStorm == InAStorm, "contract 1: the reason in a storm has the contract's words (" + Q(BattleRetreat.InAStorm) + ")");
                Check(BattleRetreat.StormLost == LostStorm, "battle-retreat.storm-lost: and so has what a lost storm brings (" + (BattleRetreat.StormLost == LostStorm ? "as it should be" : Differs(LostStorm, BattleRetreat.StormLost)) + ")");
                Check(BattleRetreat.OpenLost == OpenLost, "battle-retreat.army-gone: and what a battle lost in the open brings (" + (BattleRetreat.OpenLost == OpenLost ? "as it should be" : Differs(OpenLost, BattleRetreat.OpenLost)) + ")");
                // by chance: nobody has a way out, whatever a battle is called
                var rnd = new Random(2); int out1 = 0; string[] kinds = { Storm, Field, Village, Sally, Camp, "", null, "ambush", "a battle at sea", "Retreat" }, sides = { "attacker", "defender", "", null, "both" };
                for (int k = 0; k < 2000; k++) { string kind = kinds[rnd.Next(kinds.Length)], side = sides[rnd.Next(sides.Length)]; bool siege = rnd.Next(2) == 0; if (BattleRetreat.Not(kind, side, siege) == null || BattleRetreat.Means(kind, side, siege, attack: rnd.Next(2) == 0).Contains("you may retreat")) out1++; }
                Check(out1 == 0, "battle-retreat.every-battle: two thousand battles by chance, of any name and side: none allows a retreat or tells of one (" + out1 + ")");
                Check(!new BattleAbout().OpenRetreat, "battle-retreat.every-battle: a battle that says nothing of it allows none");
                Check(BattleRetreat.InTheOpen == Open && BattleRetreat.WithAGarrison == WithAGarrison, "contract 1: the two reasons in the open have the contract's words (" + Q(BattleRetreat.InTheOpen) + ", " + Q(BattleRetreat.WithAGarrison) + ")");
                Check(BattleGarrison.NoRetreat == Garrison, "contract 1: the garrison's reason stays as it was (" + Q(BattleGarrison.NoRetreat) + ")");
            }

            /// <summary>What the module calls a battle can come with other capitals.</summary>
            public void Capitals()
            {
                foreach (string kind in new[] { Storm, Field, Village, Sally, Camp })
                    foreach (string side in new[] { "attacker", "defender" })
                        foreach (bool siege in new[] { true, false })
                        {
                            string plain = BattleRetreat.Not(kind, side, siege, true), loud = BattleRetreat.Not(kind.ToUpperInvariant(), char.ToUpperInvariant(side[0]) + side.Substring(1), siege, true);
                            Check(plain == loud, "contract 1: " + side + ", " + kind + (siege ? ", stormed" : "") + ": capitals change nothing (" + Q(plain) + ", " + Q(loud) + ")");
                        }
            }

            /// <summary>Where the kind or the side isn't known there is no retreat, and nothing is told of one.</summary>
            public void NotKnown()
            {
                foreach (string kind in new[] { "raid", "ambush", "", " ", null, "Something new" })
                    foreach (string side in new[] { "attacker", "defender", "", null, "both" })
                    {
                        string got = BattleRetreat.Not(kind, side, false), told = BattleRetreat.Means(kind, side, false);
                        Check(BattleRetreat.Not(kind, side, false, true) == Open && BattleRetreat.Means(kind, side, false, true) == InTheOpen, "battle-attack.not-known: a battle called " + Q(kind) + ", its side " + Q(side) + ": also where a check allows a retreat there is none");
                        Check(got == Open, "battle-attack.not-known: a battle called " + Q(kind) + ", its side " + Q(side) + ": no retreat (" + Q(got) + ")");
                        Check(told == InTheOpen, "battle-attack.not-known: the same: it is told of a fight to the death, and not that it is the attacker (" + (told == InTheOpen ? "as it should be" : Differs(InTheOpen, told)) + ")");
                    }
                foreach (string kind in new[] { Field, Village, Camp, Sally })
                    foreach (string side in new[] { "", null, "both", "attackers" })
                    {
                        string got = BattleRetreat.Not(kind, side, false);
                        Check(BattleRetreat.Not(kind, side, false, true) == Open, "battle-attack.not-known: " + kind + ", and its side is " + Q(side) + ": also where a check allows a retreat there is none");
                        Check(got == Open, "battle-attack.not-known: " + kind + ", and its side is " + Q(side) + ": no retreat (" + Q(got) + ")");
                    }
                foreach (string side in new[] { "", null, "both" })
                    Check(BattleRetreat.Not(Storm, side, true) == Garrison, "battle-attack.not-known: a storm, and its side is " + Q(side) + ": no retreat, for the reason a defender has (" + Q(BattleRetreat.Not(Storm, side, true)) + ")");
            }

            /// <summary>What an attacker is told first is the unit battle-attack's; here only what comes after it is looked at, and that nobody else is told anything before it.</summary>
            private static string AfterTheBeginning(string got, bool attacks) => attacks && got != null && Regex.Match(got, "Take the field, and it is yours:|Here you may retreat\\.|This battle is fought to the end:") is Match m && m.Success ? got.Substring(m.Index) : got;

            /// <summary>Every kind of battle, from both sides: the whole sentences.</summary>
            public void WhatItBrings()
            {
                foreach (var (what, kind, side, siege, want) in new[]
                {
                    ("it storms a castle or town", Storm, "attacker", true, Storms), ("its own walls are stormed", Storm, "defender", true, Walls),
                    ("a field battle, it attacks", Field, "attacker", false, MayInTheOpen), ("a field battle, it defends", Field, "defender", false, InTheOpen),
                    ("at a village, it attacks", Village, "attacker", false, MayInTheOpen), ("at a village, it defends", Village, "defender", false, InTheOpen),
                    ("a garrison is on its side and comes out", Sally, "attacker", false, InTheOpen + FallsWithIt), ("I come out of a place it besieges", Sally, "defender", false, InTheOpen + SiegeOver),
                    ("I go at its siege camp", Camp, "defender", false, InTheOpen + SiegeOver), ("it goes at my siege camp, or I come at its own from outside while it storms", Camp, "attacker", false, MayInTheOpen + EitherWay)
                })
                {
                    string now = AfterTheBeginning(BattleRetreat.Means(kind, side, siege), side == "attacker"), death = want == MayInTheOpen + EitherWay ? InTheOpen + OverThen : want.StartsWith(MayInTheOpen) ? InTheOpen : want;
                    Check(now == death, "battle-retreat.told-at-start: " + what + ": it is told that there is no retreat, and what losing brings, word for word (" + (now == death ? "as it should be" : Differs(death, now)) + ")");
                    string whole = BattleRetreat.Means(kind, side, siege, true), got = AfterTheBeginning(whole, side == "attacker");
                    Check(got == want, "battle-retreat.lies-still: where a check allows a retreat: " + what + ": it is told whether it may retreat there, and what running and losing bring, word for word (" + (got == want ? "as it should be" : Differs(want, got)) + ")");
                    bool may = BattleRetreat.Not(kind, side, siege, true) == null;
                    Check(whole != null && whole.Contains("Here you may retreat.") == may && whole.Contains("This battle is fought to the end:") == !may, "contract 1: " + what + ": what it is told and what is refused say the same (" + (may ? "allowed" : "refused") + "; " + Q(got?.Split('.')[0]) + ")");
                }
            }

            /// <summary>A stormer reads of no way out, whatever the switches say, and a storm is the only battle that says what a lost storm brings.</summary>
            public void ToldOfAStorm()
            {
                foreach (bool open in new[] { true, false })
                    foreach (bool attack in new[] { true, false })
                        foreach (string kind in new[] { Storm, null, "", "Something new" })
                        {
                            string got = BattleRetreat.Means(kind, "attacker", true, open, attack);
                            bool begins = got != null && got.StartsWith("You are the attacker:", StringComparison.Ordinal);
                            Check(AfterTheBeginning(got, true) == Storms && begins == attack, "battle-retreat.told-at-start: it storms, the kind is " + Q(kind) + ", a check allows a retreat in the open: " + (open ? "yes" : "no") + ", battle_attack " + (attack ? "on" : "off") + ": the same words, with the attacker's beginning or without (" + (AfterTheBeginning(got, true) == Storms ? "as it should be" : Differs(Storms, AfterTheBeginning(got, true))) + ")");
                            Check(got != null && !got.Contains("you may retreat") && !got.Contains("or you retreat") && !got.Contains("the storm is called off"), "battle-retreat.every-battle: and nothing in them speaks of a way out (" + Q(got) + ")");
                        }
                foreach (string kind in new[] { Field, Village, Camp, Sally })
                    foreach (string side in new[] { "attacker", "defender" })
                        Check(!BattleRetreat.Means(kind, side, false).Contains(LostStorm) && !BattleRetreat.Means(kind, side, false).Contains("a storm has no"), "contract 1: " + kind + ", " + side + ": nothing of a lost storm");
                Check(!BattleRetreat.Means(Storm, "defender", true).Contains(LostStorm), "contract 1: nor for the garrison");
            }

            /// <summary>Where two texts part.</summary>
            private static string Differs(string want, string got)
            {
                if (got == null) return "nothing";
                int i = 0; while (i < want.Length && i < got.Length && want[i] == got[i]) i++;
                return "from letter " + i + " on it says " + Q(got.Substring(i, Math.Min(90, got.Length - i))) + " and not " + Q(want.Substring(i, Math.Min(90, want.Length - i)));
            }

            // ---------- one order ----------

            private static BattleOrder O(string what, BattleOrder then = null) => new BattleOrder { Formation = "infantry", Do = what, Then = then };
            private static string Chain(BattleOrder o) { var l = new List<string>(); for (; o != null; o = o.Then) l.Add(o.Do ?? "nothing"); return string.Join(" > ", l); }

            public void OneOrder()
            {
                foreach (string why in new[] { Open, Garrison, WithAGarrison, InAStorm })
                    foreach (string how in new[] { "retreat", "Retreat", " retreat ", "RETREAT" })
                    {
                        string got = BattleRetreat.Not(O(how), why);
                        Check(got == why, "battle-retreat.none-there: \"" + how + "\" is refused with the battle's reason (" + Q(got) + ")");
                    }
                foreach (string how in new[] { "fall back", "stop", "charge", "go", "advance", "follow", "rules", "", null })
                    Check(BattleRetreat.Not(O(how), Open) == null, "battle-retreat.none-there: " + Q(how) + " is no retreat, and nothing is refused (" + Q(BattleRetreat.Not(O(how), Open)) + ")");
                Check(BattleRetreat.Not(O("retreat"), null) == null, "battle-retreat.where-allowed: where it may retreat nothing is refused (" + Q(BattleRetreat.Not(O("retreat"), null)) + ")");
                Check(BattleRetreat.Not((BattleOrder)null, Open) == null && BattleRetreat.Not((BattleOrder)null, null) == null, "contract 1: no order throws nothing");
            }

            public void WhatFollows()
            {
                (string what, Func<BattleOrder> order, string left)[] chains =
                {
                    ("a march and then a retreat", () => O("go", O("retreat")), "go"), ("a retreat in the middle", () => O("go", O("charge", O("retreat", O("stop")))), "go > charge"),
                    ("none in it", () => O("go", O("charge", O("stop"))), "go > charge > stop"), ("one order alone", () => O("go"), "go"),
                    ("a retreat far down, written large", () => O("advance", O("go", O("charge", O("fall back", O("Retreat"))))), "advance > go > charge > fall back"),
                    ("two of them", () => O("go", O("retreat", O("charge", O("retreat")))), "go")
                };
                foreach (var (what, order, left) in chains)
                {
                    BattleOrder o = order(); string before = Chain(o); bool cut = BattleRetreat.Cut(o, Open), should = left != before;
                    Check(cut == should && Chain(o) == left, "battle-retreat.none-there: " + what + ": " + (should ? "it goes, with all that would follow it" : "nothing is taken away") + " (" + before + " became " + Chain(o) + ", " + cut + ")");
                    Check(!BattleRetreat.Cut(o, Open), "battle-retreat.none-there: " + what + ": looked at again there is nothing left to cut");
                    o = order(); cut = BattleRetreat.Cut(o, InAStorm);
                    Check(cut == should && Chain(o) == left, "battle-retreat.none-there: " + what + ", in a storm: the same (" + Chain(o) + ", " + cut + ")");
                    o = order(); cut = BattleRetreat.Cut(o, null);
                    Check(!cut && Chain(o) == before, "battle-retreat.where-allowed: " + what + ", where it may retreat: nothing is taken away (" + Chain(o) + ", " + cut + ")");
                }
                Check(!BattleRetreat.Cut(null, Open) && !BattleRetreat.Cut(null, null), "contract 1: no order, nothing to cut");
            }

            private static BattleWritten W(string steps, out List<string> faults) => BattleWritten.Read(("{'name': 'away', 'start': 'a', 'steps': {" + steps + "}}").Replace('\'', '"'), out faults);
            private const string With = "'a': {'order': {'do': 'go', 'at': [10, 0]}, 'rules': [{'if': 'seconds_in_step > 5', 'go_on': 'b'}]}, 'b': {'order': {'do': 'retreat'}, 'rules': [{'if': 'false', 'end': true}]}";
            private const string Without = "'a': {'order': {'do': 'go', 'at': [10, 0]}, 'rules': [{'if': 'seconds_in_step > 5', 'end': 'done, no retreat'}]}";

            public void Written()
            {
                BattleWritten with = W(With, out List<string> f);
                Check(with != null, "contract 1: a written order with a retreat can be read, and is kept for other battles (" + string.Join("; ", f ?? new List<string>()) + ")");
                string no = with == null ? null : BattleRetreat.Not(with, Open);
                Check(no == "its step \"b\" gives \"retreat\", and " + Open, "battle-retreat.none-there: in the open it can't be started, and the step is named (" + Q(no) + ")");
                Check(with != null && BattleRetreat.Not(with, null) == null, "battle-retreat.where-allowed: where it may retreat it can (" + Q(with == null ? null : BattleRetreat.Not(with, null)) + ")");
                BattleWritten without = W(Without, out f);
                Check(without != null && BattleRetreat.Not(without, Open) == null, "battle-retreat.none-there: one that only speaks of a retreat gives none (" + (without == null ? string.Join("; ", f) : Q(BattleRetreat.Not(without, Open))) + ")");
                foreach (string name in BattleWritten.OurNames.ToList()) Check(BattleRetreat.Not(BattleWritten.Ours(name), Open) == null, "battle-retreat.none-there: our own \"" + name + "\" gives none and can be used in the open (" + Q(BattleRetreat.Not(BattleWritten.Ours(name), Open)) + ")");
                string beside = with == null ? null : BattleRetreat.Not(with, WithAGarrison);
                Check(beside == "its step \"b\" gives \"retreat\", and " + WithAGarrison, "battle-retreat.with-garrison: nor where a garrison fights beside it, and that reason is named (" + Q(beside) + ")");
                string storm = with == null ? null : BattleRetreat.Not(with, InAStorm);
                Check(storm == "its step \"b\" gives \"retreat\", and " + InAStorm, "battle-retreat.none-there: nor in a storm, and that reason is named (" + Q(storm) + ")");
                foreach (string name in BattleWritten.OurNames.ToList()) Check(BattleRetreat.Not(BattleWritten.Ours(name), InAStorm) == null, "battle-retreat.none-there: our own \"" + name + "\" gives none and can be used in a storm");
                Check(BattleRetreat.Not((BattleWritten)null, Open) == null, "contract 1: no written order throws nothing");
            }

            /// <summary>The same holds as for a stormed garrison: given the garrison's reason, each of the three says what BattleGarrison says.</summary>
            public void LikeTheGarrison()
            {
                var rnd = new Random(7); int wrong = 0; string first = null;
                string[] what = { "go", "charge", "retreat", "Retreat", "stop", "fall back", "advance", "rules", " retreat" };
                for (int k = 0; k < 500; k++)
                {
                    int n = 1 + rnd.Next(5); int[] pick = Enumerable.Range(0, n).Select(_ => rnd.Next(what.Length)).ToArray();
                    BattleOrder Make() { BattleOrder o = null; for (int i = n - 1; i >= 0; i--) o = O(what[pick[i]], o); return o; }
                    BattleOrder a = Make(), b = Make();
                    bool same = BattleRetreat.Not(a, Garrison) == BattleGarrison.Not(b) && BattleRetreat.Cut(a, Garrison) == BattleGarrison.Cut(b) && Chain(a) == Chain(b);
                    if (!same) { wrong++; first = first ?? Chain(Make()); }
                }
                Check(wrong == 0, "battle-retreat.none-there: five hundred chains of orders: the same is refused and cut as for a stormed garrison (" + wrong + " otherwise" + (first == null ? "" : ", first " + first) + ")");
                foreach (string steps in new[] { With, Without })
                {
                    BattleWritten w = W(steps, out _);
                    Check(w != null && BattleRetreat.Not(w, Garrison) == BattleGarrison.Not(w), "battle-retreat.none-there: a written order " + (steps == With ? "with" : "without") + " a retreat: as for a stormed garrison (" + Q(w == null ? null : BattleRetreat.Not(w, Garrison)) + ")");
                }
            }

            // ---------- a full retreat, from its beginning to its end ----------

            private static string State(BattleFullRetreat r) => (r.Stands ? "stands" : "doesn't stand") + (r.Declared ? ", declared" : "") + ", " + r.Off + " off, " + r.Fell + " fell";
            private static BattleFullRetreat Full(double t = 741, int toCome = 1271, int formations = 3) { var r = new BattleFullRetreat(); r.Look(formations, formations, t, toCome); return r; }
            private static void Go(BattleFullRetreat r, int off, int fell) { for (int i = 0; i < Math.Max(off, fell); i++) { if (i < off) r.Gone(false); if (i < fell) r.Gone(true); } }

            public void Becomes()
            {
                var r = new BattleFullRetreat();
                Check(!r.Stands && !r.Declared && r.Off == 0 && r.Fell == 0 && r.Told(0) == null, "battle-retreat.full: in the beginning there is none, and nothing is told of one (" + State(r) + ", " + Q(r.Told(0)) + ")");
                foreach (var (what, with, on, full) in new[]
                {
                    ("three formations, nobody retreats", 3, 0, false), ("one of three retreats", 3, 1, false), ("two of three", 3, 2, false), ("all three", 3, 3, true), ("the only one it has", 1, 1, true), ("seven of eight", 8, 7, false), ("all eight", 8, 8, true)
                })
                {
                    var one = new BattleFullRetreat();
                    bool said = one.Look(with, on, 100, 50);
                    Check(said == full && one.Stands == full && !one.Declared, "battle-retreat.full: " + what + ": " + (full ? "a full retreat" : "no full retreat") + " (" + said + "; " + State(one) + ")");
                }
                var none = new BattleFullRetreat();
                Check(!none.Look(0, 0, 5, 0) && !none.Stands, "battle-retreat.full: nobody is in any formation and none was ordered: that isn't one (" + State(none) + ")");
                var died = new BattleFullRetreat();
                died.Look(3, 2, 10, 0);
                Check(died.Look(2, 2, 12, 0), "battle-retreat.full: the one that wasn't on a retreat has died out: every formation that has men is on one now (" + State(died) + ")");
            }

            /// <summary>It stands on when the last of its men has fallen or left the field.</summary>
            public void StandsOn()
            {
                BattleFullRetreat r = Full();
                bool two = r.Look(2, 2, 742, 1271), one = r.Look(1, 1, 750, 1271), nobody = r.Look(0, 0, 760, 1271), later = r.Look(0, 0, 900, 1271);
                Check(two && one && nobody && later && r.Stands, "battle-retreat.full: one formation after the other is off the field, and then nobody is left: it stands on (" + two + ", " + one + ", " + nobody + ", " + later + ")");
                Check((r.Told(0) ?? "").StartsWith("Your whole army was on a retreat from 741 s on."), "battle-retreat.told-after: and it is told from its beginning on, not from a later look (" + Q(r.Told(0)) + ")");
                Check(r.Look(1, 1, 901, 1270) && r.Stands, "battle-retreat.late-comers: newcomers in an empty formation who were sent after the others: it stands on (" + State(r) + ")");
                BattleFullRetreat off = Full(); off.Look(3, 2, 750, 0);
                Check(!off.Look(0, 0, 760, 0) && !off.Stands, "contract 3: it was called off, and then nobody is left: it stays as it was, there is none (" + State(off) + ")");
            }

            public void CalledOff()
            {
                foreach (var (what, with, on) in new[] { ("one of three charges", 3, 2), ("all three charge", 3, 0), ("newcomers hold their ground", 4, 3), ("the last one stops", 1, 0) })
                {
                    BattleFullRetreat r = Full();
                    Go(r, 5, 2);
                    bool said = r.Look(with, on, 760, 1200);
                    Check(!said && !r.Stands && r.Told(10) == null, "battle-retreat.called-off: " + what + ": it is called off, and nothing is told of one (" + said + "; " + State(r) + "; " + Q(r.Told(10)) + ")");
                }
            }

            public void Anew()
            {
                BattleFullRetreat r = Full();
                Go(r, 30, 12);
                bool counted = r.Off == 30 && r.Fell == 12;
                r.Look(3, 1, 760, 1271);
                Go(r, 7, 9);          // they leave and fall while it doesn't stand
                bool again = r.Look(3, 3, 800, 1100);
                Check(counted && again && r.Stands && r.Off == 0 && r.Fell == 0, "contract 3: called off and ordered anew: it counts from nothing again, also not those of the time between (" + (counted ? "" : "it hadn't counted 30 and 12; ") + State(r) + ")");
                Go(r, 4, 1);
                string told = r.Told(2);
                Check(r.Off == 4 && r.Fell == 1 && (told ?? "").StartsWith("Your whole army was on a retreat from 800 s on.") && told.Contains("4 of them got off the field"), "contract 3: and it has a beginning of its own (" + State(r) + "; " + Q(told) + ")");
            }

            /// <summary>Once the battle is declared decided nothing calls it off any more.</summary>
            public void Declares()
            {
                BattleFullRetreat r = Full();
                r.Declare(753);
                Check(r.Stands && r.Declared, "battle-retreat.led-off: the battle is declared decided while it stands: it stands on (" + State(r) + ")");
                bool one = r.Look(3, 2, 754, 1269), all = r.Look(3, 0, 755, 1269), more = r.Look(5, 1, 756, 1269), nobody = r.Look(0, 0, 790, 1269), back = r.Look(2, 0, 800, 1269);
                Check(one && all && more && nobody && back && r.Stands && r.Declared, "battle-retreat.led-off: other orders, newcomers, nobody left: nothing calls it off any more (" + one + ", " + all + ", " + more + ", " + nobody + ", " + back + "; " + State(r) + ")");
                Go(r, 160, 52);
                Check(r.Off == 160 && r.Fell == 52, "battle-retreat.told-after: and who leaves or falls after that still counts (" + State(r) + ")");
                BattleFullRetreat q = Full();
                Go(q, 20, 3); q.Declare(753); q.Look(3, 1, 754, 10); q.Look(3, 3, 755, 10); Go(q, 1, 1);
                Check(q.Off == 21 && q.Fell == 4 && (q.Told(0) ?? "").StartsWith("Your whole army was on a retreat from 741 s on. The battle was declared lost at 753 s;"), "contract 3: a look at which one had another order, and then all are on it again: still the same retreat, nothing begins anew (" + State(q) + "; " + Q(q.Told(0)) + ")");
            }

            public void DeclaredWithoutOne()
            {
                var never = new BattleFullRetreat();
                never.Declare(500);
                Check(!never.Stands && !never.Declared && never.Told(5) == null, "contract 3: declared without a full retreat: nothing changes (" + State(never) + "; " + Q(never.Told(5)) + ")");
                never.Look(3, 2, 501, 0);
                Check(!never.Stands && !never.Declared, "contract 3: also not at the next look (" + State(never) + ")");
                BattleFullRetreat off = Full(); off.Look(3, 1, 745, 0); off.Declare(750);
                Check(!off.Stands && !off.Declared && off.Told(5) == null, "contract 3: it had been called off before: no retreat, nothing told (" + State(off) + "; " + Q(off.Told(5)) + ")");
            }

            /// <summary>I took the army out of it, by my key or by changing sides: over for good, whatever was or will be declared.</summary>
            public void Ends()
            {
                foreach (var (what, make) in new (string, Func<BattleFullRetreat>)[]
                {
                    ("while it stands", () => Full()), ("after the battle was declared decided", () => { BattleFullRetreat r = Full(); r.Declare(753); return r; }), ("after it was declared won", () => { BattleFullRetreat r = Full(); r.Declare(753, true); return r; }),
                    ("after the last man had left the field", () => { BattleFullRetreat r = Full(); r.Declare(753); r.Look(0, 0, 790, 0); return r; }), ("when it had been called off", () => { BattleFullRetreat r = Full(); r.Look(3, 1, 745, 0); return r; }), ("when there never was one", () => new BattleFullRetreat())
                })
                {
                    BattleFullRetreat r = make();
                    r.End();
                    Check(!r.Stands && r.Told(5) == null, "battle-retreat.stands-alone: I take the army back " + what + ": none stands any more, and nothing is told of one (" + State(r) + "; " + Q(r.Told(5)) + ")");
                    bool all = r.Look(3, 3, 800, 10), nobody = r.Look(0, 0, 801, 10), again = r.Look(1, 1, 802, 10);
                    r.Declare(803); bool after = r.Look(2, 2, 804, 10);
                    Check(!all && !nobody && !again && !after && !r.Stands && r.Told(5) == null, "contract 3: " + what + ": nor later, whatever is looked at or declared (" + all + ", " + nobody + ", " + again + ", " + after + "; " + State(r) + "; " + Q(r.Told(5)) + ")");
                    int off = r.Off, fell = r.Fell;
                    Go(r, 3, 3); r.End();
                    Check(r.Off == off && r.Fell == fell && !r.Stands, "contract 3: " + what + ": and nobody is counted any more (" + off + " and " + fell + ", then " + State(r) + ")");
                }
            }

            /// <summary>Only men who go while it stands count, each once.</summary>
            public void WhoCounts()
            {
                var r = new BattleFullRetreat();
                Go(r, 10, 40);
                Check(r.Off == 0 && r.Fell == 0, "contract 3: nobody is counted while there is no full retreat (" + State(r) + ")");
                r.Look(3, 2, 700, 0);
                Go(r, 3, 3);
                r.Look(3, 3, 741, 0);
                Check(r.Off == 0 && r.Fell == 0, "contract 3: men who fell or ran before it was a full one don't count (" + State(r) + ")");
                Go(r, 2, 0); r.Gone(true);
                Check(r.Off == 2 && r.Fell == 1, "contract 3: two leave the field and one falls: counted so (" + State(r) + ")");
                r.Look(0, 0, 750, 0); r.Gone(false);
                Check(r.Off == 3 && r.Fell == 1, "contract 3: somebody leaves after the last look saw nobody any more: he counts too (" + State(r) + ")");
                r.Look(2, 0, 755, 0);
                int off = r.Off, fell = r.Fell;
                Go(r, 6, 6);
                Check(r.Off == off && r.Fell == fell, "contract 3: nor once it was called off (" + off + " and " + fell + ", then " + State(r) + ")");
            }

            // ---------- what is told of it ----------

            private static string Words(int from, int? declared, int off, int fell, int left, int toCome, bool won = false) =>
                "Your whole army was on a retreat from " + from + " s on. " + (declared == null ? "The battle was left before it was decided." : "The battle was declared " + (won ? "won" : "lost") + " at " + declared + " s; your men ran on, and nobody came in any more.")
                + " " + off + " of them got off the field, " + fell + " fell on the way and " + left + " were still on it at the end." + (toCome > 0 ? " " + toCome + " never came in." : "");

            public void IsTold()
            {
                BattleFullRetreat r = Full(741, 1271);
                Go(r, 100, 40);
                r.Declare(753);
                r.Look(3, 3, 760, 1269);
                Go(r, 60, 12);
                string told = r.Told(3), want = "Your whole army was on a retreat from 741 s on. The battle was declared lost at 753 s; your men ran on, and nobody came in any more. 160 of them got off the field, 52 fell on the way and 3 were still on it at the end. 1269 never came in.";
                Check(told == want, "battle-retreat.told-after: the whole of it, word for word (" + (told == want ? "as it should be" : Differs(want, told)) + ")");
                Check(r.Told(3) == told, "contract 3: asked again it says the same (" + Q(r.Told(3)) + ")");
                BattleFullRetreat left = Full(1204, 0);
                Go(left, 0, 2);
                told = left.Told(1311); want = Words(1204, null, 0, 2, 1311, 0);
                Check(told == want, "battle-retreat.told-after: I left the battle before it was decided: that is said, and numbers over a thousand have no point in them (" + (told == want ? "as it should be" : Differs(want, told)) + ")");
                // seconds as a man reads them
                var parts = new BattleFullRetreat();
                parts.Look(2, 2, 741.2, 5); parts.Declare(753.1);
                told = parts.Told(0) ?? "";
                Check(told.StartsWith("Your whole army was on a retreat from 741 s on. The battle was declared lost at 753 s;"), "contract 3: whole seconds, whatever the clock says (" + Q(told) + ")");
            }

            /// <summary>Mine broke at the same moment: its army runs, and has won.</summary>
            public void ToldAsWon()
            {
                BattleFullRetreat r = Full(741, 1271);
                Go(r, 100, 40);
                r.Declare(753, true);
                bool on = r.Look(3, 1, 754, 1269);
                Go(r, 60, 12);
                string told = r.Told(3), want = Words(741, 753, 160, 52, 3, 1269, true);
                Check(on && r.Declared && told == want, "contract 3: declared won for the army that runs: it is led to its end all the same, and told as won (" + on + "; " + (told == want ? "as it should be" : Differs(want, told)) + ")");
                BattleFullRetreat lost = Full(); lost.Declare(753, false);
                Check((lost.Told(0) ?? "").Contains("The battle was declared lost at 753 s;"), "contract 3: and as lost when it is lost (" + Q(lost.Told(0)) + ")");
            }

            /// <summary>Who never came in: only when it is known and somebody was left; the number of the last look.</summary>
            public void StillToCome()
            {
                foreach (var (what, looks, want) in new[]
                {
                    ("1269 at the last look", new[] { 1271, 1270, 1269 }, " 1269 never came in."), ("nobody was left", new[] { 0 }, null), ("it isn't known", new[] { -1 }, null), ("the last of them had come in", new[] { 40, 12, 0 }, null), ("one", new[] { 1 }, " 1 never came in."),
                    ("known at first, and at the last look not any more", new[] { 40, -1 }, null)
                })
                {
                    var r = new BattleFullRetreat();
                    double t = 700; foreach (int n in looks) r.Look(2, 2, t += 5, n);
                    string told = r.Told(4) ?? "";
                    Check(want == null ? told.Length > 0 && !told.Contains("never came in") : told.EndsWith("at the end." + want), "battle-retreat.told-after: who never came in, " + what + ": " + (want == null ? "nothing is said of it" : "\"" + want.Trim() + "\"") + " (" + Q(told) + ")");
                }
                BattleFullRetreat gone = Full(741, 1271);
                gone.Look(0, 0, 790, 1269);
                Check((gone.Told(0) ?? "").EndsWith(" 1269 never came in."), "contract 3: the number of the last look, also when nobody was on the field any more (" + Q(gone.Told(0)) + ")");
            }

            /// <summary>Nothing here throws, whatever it is given.</summary>
            public void OddNumbers()
            {
                foreach (var (with, on, t, toCome) in new[] { (-1, -1, -5.0, -7), (3, 5, 1.0, 0), (0, 4, 2.0, 0), (int.MaxValue, int.MaxValue, double.MaxValue, int.MaxValue), (2, 2, double.NaN, -1), (2, 1, double.PositiveInfinity, 3), (2, -3, 0.0, 0) })
                {
                    var r = new BattleFullRetreat(); string how = null;
                    try { r.Look(with, on, t, toCome); r.Gone(true); r.Gone(false); r.Told(-4); r.Declare(t); r.Declare(t); r.Look(with, on, t, toCome); r.Told(int.MaxValue); }
                    catch (Exception e) { how = e.GetType().Name; }
                    Check(how == null, "contract 3: nothing throws at " + with + " formations, " + on + " on a retreat, at " + t + " s, " + toCome + " to come (" + (how ?? State(r)) + ")");
                }
            }

            /// <summary>Two thousand battles by chance beside a plain account of my own of what the entries say.</summary>
            public void ByChance()
            {
                var rnd = new Random(41); int wrong = 0; string first = null; int stood = 0, declaredOnes = 0;
                for (int k = 0; k < 2000; k++)
                {
                    var r = new BattleFullRetreat(); var log = new List<string>();
                    bool stands = false, declared = false, won = false, ended = false; int off = 0, fell = 0, from = 0, at = 0, toCome = 0, t = rnd.Next(1000);
                    string bad = null;
                    for (int i = 0; i < 40 && bad == null; i++)
                    {
                        t += 1 + rnd.Next(4);
                        if (rnd.Next(150) == 0) { r.End(); stands = declared = false; ended = true; log.Add("I take it back"); }
                        switch (rnd.Next(8))
                        {
                            case 0: case 1: { bool f = rnd.Next(2) == 0; r.Gone(f); if (stands) { if (f) fell++; else off++; } log.Add(f ? "one falls" : "one leaves"); break; }
                            case 2: if (!declared && rnd.Next(4) == 0) { bool w = rnd.Next(4) == 0; r.Declare(t, w); if (stands) { declared = true; won = w; at = t; } log.Add("declared " + (w ? "won" : "lost") + " at " + t); if (i < 39 && !stands) i = 40; } break;   // a battle is declared once
                            default:
                            {
                                int with = rnd.Next(5), on = rnd.Next(3) == 0 ? rnd.Next(with + 1) : with, next = rnd.Next(3) == 0 ? 0 : rnd.Next(2000);
                                bool said = r.Look(with, on, t, next);
                                if (ended) { }
                                else if (with > 0 && on == with) { if (!stands) { stands = true; from = t; off = 0; fell = 0; } }
                                else if (with > 0 && !declared) stands = false;
                                toCome = next;
                                log.Add(on + " of " + with + " at " + t);
                                if (said != stands) bad = "said " + said;
                                break;
                            }
                        }
                        if (bad == null && (r.Stands != stands || !ended && r.Declared != declared || stands && (r.Off != off || r.Fell != fell))) bad = State(r) + " and not " + (stands ? "standing" : "none") + (declared ? ", declared" : "") + ", " + off + " off, " + fell + " fell";
                        if (bad == null)
                        {
                            int left = rnd.Next(300); string told = r.Told(left), want = stands ? Words(from, declared ? at : (int?)null, off, fell, left, toCome, won) : null;
                            if ((told ?? "").Replace(" 1 was still", " 1 were still") != (want ?? "") || (told == null) != (want == null)) bad = "told " + Q(told) + " and not " + Q(want);
                        }
                        if (declared) i += rnd.Next(2);
                    }
                    if (stands) stood++; if (declared) declaredOnes++;
                    if (bad != null) { wrong++; first = first ?? string.Join(", ", log.Skip(Math.Max(0, log.Count - 6))) + ": " + bad; }
                }
                Check(wrong == 0 && stood > 300 && declaredOnes > 100, "battle-retreat.full: two thousand battles by chance, " + stood + " of them with a full retreat at the end and " + declaredOnes + " declared during one: begun, called off, taken back by me, counted and told as the entries say (" + wrong + " wrong" + (first == null ? "" : "; first: " + first) + ")");
            }

            // ---------- who leads when the battle is declared decided ----------

            /// <summary>BattleLead.Decide(true), found by its name so that this file says what is missing.</summary>
            private static bool? Decide(BattleLead l, bool full)
            {
                MethodInfo m = typeof(BattleLead).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).FirstOrDefault(x => x.Name == "Decide" && x.GetParameters().Length == 1 && x.GetParameters()[0].ParameterType == typeof(bool));
                return m == null ? (bool?)null : (bool)m.Invoke(l, new object[] { full });
            }
            private static BattleLead Lead(bool leads) { var l = new BattleLead(180, 420, 20, 3); if (leads) l.Carried(); return l; }
            private static string Says(BattleLead l) => (l.Leads ? "leads" : "doesn't lead") + (l.Decided ? ", decided" : "") + (l.Out ? ", out" : "") + (l.Takes ? ", takes answers" : ", takes none");

            public void DecidedDuringIt()
            {
                foreach (bool leads in new[] { true, false })
                {
                    BattleLead l = Lead(leads);
                    bool? back = Decide(l, true);
                    Check(back == false && l.Decided && !l.Takes && l.Leads == leads, "battle-retreat.led-off: declared decided during a full retreat" + (leads ? "" : ", but it doesn't lead") + ": decided all the same, nothing is handed back, and who leads stays as it was (" + (back?.ToString() ?? "no such call") + "; " + Says(l) + ")");
                }
                BattleLead late = Lead(true);
                Decide(late, true);
                late.Heard(); late.Carried();
                Check(late.Decided && !late.Takes && late.Leads, "battle-retreat.led-off: an answer that comes later isn't carried out, and it leads its retreat on (" + Says(late) + ")");
                BattleLead key = Lead(true);
                Decide(key, true);
                bool mine = key.MyKey();
                Check(mine && !key.Leads && key.Out && !key.Takes, "battle-retreat.stands-alone: my key hands it back, also after the battle was declared decided (" + mine + "; " + Says(key) + ")");
            }

            public void DecidedAsBefore()
            {
                foreach (bool leads in new[] { true, false })
                {
                    BattleLead a = Lead(leads), b = Lead(leads);
                    bool plain = a.Decide(); bool? said = Decide(b, false);
                    Check(plain == leads && !a.Leads && a.Decided && !a.Takes && said == plain && !b.Leads && b.Decided && !b.Takes, "battle-orders.battle-over: declared decided without a full retreat" + (leads ? "" : ", and it doesn't lead") + ": as before, the agent no longer leads (" + plain + ", " + (said?.ToString() ?? "no such call") + "; " + Says(a) + " | " + Says(b) + ")");
                }
            }
        }
    }
}
